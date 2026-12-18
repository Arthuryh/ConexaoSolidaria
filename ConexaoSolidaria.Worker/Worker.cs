using ConexaoSolidaria.Contracts;
using MySqlConnector;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ConexaoSolidaria.Worker;

internal sealed class Worker(ConnectionFactory fabrica, MySqlDataSource dados, ProcessadorDoacoes processador,
    ILogger<Worker> logger) : BackgroundService
{
    private volatile bool _consumindo;
    public bool Consumindo => _consumindo;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumirAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception erro)
            {
                logger.LogWarning("Falha no consumo ({Tipo}). Nova conexão em 3 s.", erro.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    private async Task ConsumirAsync(CancellationToken ct)
    {
        // Na retomada de um volume, só assinar a fila depois que o banco responder.
        await using (var banco = await dados.OpenConnectionAsync(ct))
        {
            if (!await banco.PingAsync(ct)) throw new IOException("MySQL indisponível.");
        }
        await using var conexao = await fabrica.CreateConnectionAsync(ct);
        await using var canal = await conexao.CreateChannelAsync(cancellationToken: ct);
        await Mensageria.DeclararFilasAsync(canal, ct);
        await canal.BasicQosAsync(0, 1, false, ct);

        var fim = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumidor = new AsyncEventingBasicConsumer(canal);
        Task Encerrar()
        {
            fim.TrySetResult();
            return Task.CompletedTask;
        }
        canal.ChannelShutdownAsync += (_, _) => Encerrar();
        consumidor.UnregisteredAsync += (_, _) => Encerrar();
        consumidor.ReceivedAsync += async (_, entrega) =>
        {
            try
            {
                if (await processador.ProcessarAsync(entrega.Body, ct))
                    await canal.BasicAckAsync(entrega.DeliveryTag, multiple: false, ct);
                else
                    await canal.BasicRejectAsync(entrega.DeliveryTag, requeue: false, ct);
            }
            catch (Exception erro)
            {
                // Se o ACK falhar, fechar o canal permite reentrega com o mesmo IdDoacao.
                fim.TrySetException(erro);
            }
        };

        await canal.BasicConsumeAsync(Mensageria.Fila, autoAck: false, consumidor, ct);
        logger.LogInformation("Consumindo {Fila}.", Mensageria.Fila);
        _consumindo = true;
        try
        {
            await fim.Task.WaitAsync(ct);
        }
        finally
        {
            _consumindo = false;
        }
    }
}
