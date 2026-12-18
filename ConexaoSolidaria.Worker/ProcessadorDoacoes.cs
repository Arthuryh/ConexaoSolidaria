using System.Data.Common;
using System.Text.Json;
using ConexaoSolidaria.Contracts;

namespace ConexaoSolidaria.Worker;

public interface ITransacaoDoacao : IAsyncDisposable
{
    Task<bool> RegistrarSeNovaAsync(DoacaoRecebidaEvent doacao, CancellationToken ct);
    Task SomarAsync(long idCampanha, decimal valor, CancellationToken ct);
    Task ConfirmarAsync(CancellationToken ct);
}

public sealed class ProcessadorDoacoes(
    Func<CancellationToken, Task<ITransacaoDoacao>> abrirTransacao,
    ILogger<ProcessadorDoacoes> logger)
{
    private const int MaximoTentativas = 3;

    public async Task<bool> ProcessarAsync(ReadOnlyMemory<byte> corpo, CancellationToken ct)
    {
        DoacaoRecebidaEvent? doacao;
        try
        {
            doacao = JsonSerializer.Deserialize<DoacaoRecebidaEvent>(corpo.Span, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            doacao = null;
        }

        if (doacao is null || !doacao.Valido())
        {
            logger.LogWarning("Evento inválido. Destino {Fila}.", Mensageria.FilaErro);
            return false;
        }

        for (var tentativa = 1; ; tentativa++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var transacao = await abrirTransacao(ct);
                var nova = await transacao.RegistrarSeNovaAsync(doacao, ct);
                if (nova)
                    await transacao.SomarAsync(doacao.IdCampanha, doacao.ValorDoacao, ct);
                await transacao.ConfirmarAsync(ct);
                logger.LogInformation("Doação {IdDoacao} confirmada. Nova = {Nova}.", doacao.IdDoacao, nova);
                return true;
            }
            catch (Exception erro) when (!ct.IsCancellationRequested)
            {
                if (tentativa == MaximoTentativas || !Transitorio(erro))
                {
                    logger.LogError("Doação {IdDoacao} falhou ({Tipo}) na tentativa {N}. Destino {Fila}.",
                        doacao.IdDoacao, erro.GetType().Name, tentativa, Mensageria.FilaErro);
                    return false;
                }

                logger.LogWarning("Falha transitória na tentativa {N} da doação {IdDoacao}.",
                    tentativa, doacao.IdDoacao);
                await Task.Delay(TimeSpan.FromMilliseconds(500 * tentativa), ct);
            }
        }
    }

    private static bool Transitorio(Exception erro) =>
        erro is DbException { IsTransient: true } or TimeoutException or IOException;
}
