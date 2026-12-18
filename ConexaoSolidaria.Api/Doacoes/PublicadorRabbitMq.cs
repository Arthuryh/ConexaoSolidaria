using System.Text.Json;
using ConexaoSolidaria.Api.Infraestrutura;
using ConexaoSolidaria.Contracts;
using RabbitMQ.Client;

namespace ConexaoSolidaria.Api.Doacoes;

public enum ResultadoPublicacao { Confirmada, Recusada, SemConfirmacao }

public interface IPublicador
{
    Task<ResultadoPublicacao> PublicarAsync(DoacaoRecebidaEvent evento,
        Func<CancellationToken, Task<bool>> revalidar, CancellationToken ct);
}

public sealed class PublicadorRabbitMq(IConfiguration config, ILogger<PublicadorRabbitMq> logger)
    : IPublicador, IAsyncDisposable
{
    // O canal não admite publicações concorrentes. Mantemos um único produtor para o MVP.
    private readonly SemaphoreSlim exclusao = new(1, 1);
    private IConnection? conexao;
    private IChannel? canal;

    public async Task<ResultadoPublicacao> PublicarAsync(DoacaoRecebidaEvent evento,
        Func<CancellationToken, Task<bool>> revalidar, CancellationToken ct)
    {
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(8));
        var adquirido = false;
        try
        {
            await exclusao.WaitAsync(prazo.Token);
            adquirido = true;
            var ativo = await ObterCanalAsync(prazo.Token);
            // A campanha pode ter encerrado enquanto este pedido aguardava o canal.
            if (!await revalidar(prazo.Token)) return ResultadoPublicacao.Recusada;
            var propriedades = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                Type = nameof(DoacaoRecebidaEvent),
                MessageId = evento.IdDoacao.ToString("D")
            };
            var corpo = JsonSerializer.SerializeToUtf8Bytes(evento, JsonSerializerOptions.Web);
            // Com rastreamento ligado, o await inclui a confirmação ou a falha de roteamento.
            await ativo.BasicPublishAsync("", Mensageria.Fila, mandatory: true, propriedades, corpo, prazo.Token);
            return ResultadoPublicacao.Confirmada;
        }
        catch (Exception erro) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Publicação {IdDoacao} sem confirmação ({Tipo}).", evento.IdDoacao, erro.GetType().Name);
            return ResultadoPublicacao.SemConfirmacao;
        }
        finally
        {
            if (adquirido) exclusao.Release();
        }
    }

    private async Task<IChannel> ObterCanalAsync(CancellationToken ct)
    {
        if (canal is { IsOpen: true }) return canal;
        if (canal != null) await canal.DisposeAsync();
        if (conexao is not { IsOpen: true })
        {
            if (conexao != null) await conexao.DisposeAsync();
            var fabrica = Mensageria.CriarFabrica(config["RABBITMQ_HOST"] ?? "localhost",
                config.Exigir("RABBITMQ_DEFAULT_USER"), config.Exigir("RABBITMQ_DEFAULT_PASS"),
                config.GetValue("RABBITMQ_PORT", 5672));
            fabrica.AutomaticRecoveryEnabled = false;
            conexao = await fabrica.CreateConnectionAsync(ct);
        }

        var opcoes = new CreateChannelOptions(publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);
        var novo = await conexao.CreateChannelAsync(opcoes, ct);
        try
        {
            await Mensageria.DeclararFilasAsync(novo, ct);
            return canal = novo;
        }
        catch
        {
            await novo.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (canal != null) await canal.DisposeAsync();
        if (conexao != null) await conexao.DisposeAsync();
        exclusao.Dispose();
    }
}
