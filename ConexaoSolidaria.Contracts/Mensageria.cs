using RabbitMQ.Client;

namespace ConexaoSolidaria.Contracts;

public static class Mensageria
{
    public const string Fila = "doacoes.v1";
    public const string FilaErro = "doacoes.v1.erro";

    public static ConnectionFactory CriarFabrica(string host, string usuario, string senha, int porta = 5672) =>
        new()
        {
            HostName = host,
            Port = porta,
            UserName = usuario,
            Password = senha,
            RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
            RequestedHeartbeat = TimeSpan.FromSeconds(15)
        };

    public static async Task DeclararFilasAsync(IChannel canal, CancellationToken ct)
    {
        await canal.QueueDeclareAsync(FilaErro, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: ct);
        await canal.QueueDeclareAsync(Fila, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = FilaErro
            }, cancellationToken: ct);
    }
}
