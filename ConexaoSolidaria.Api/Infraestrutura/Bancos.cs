using MySqlConnector;

namespace ConexaoSolidaria.Api.Infraestrutura;

public sealed class Bancos(IConfiguration config)
{
    public MySqlConnection Identidade() => Criar("Identidade");
    public MySqlConnection Arrecadacao() => Criar("Arrecadacao");

    private MySqlConnection Criar(string baseDados) => new(new MySqlConnectionStringBuilder
    {
        Server = config["MYSQL_HOST"] ?? "localhost",
        Port = config.GetValue<uint?>("MYSQL_PORT") ?? 3306,
        Database = baseDados,
        UserID = "api",
        Password = config.Exigir("MYSQL_API_PASSWORD"),
        DateTimeKind = MySqlDateTimeKind.Utc,
        ConnectionTimeout = 5,
        UseAffectedRows = false
    }.ConnectionString);
}

public static class Configuracao
{
    public static string Exigir(this IConfiguration config, string nome) =>
        !string.IsNullOrWhiteSpace(config[nome]) ? config[nome]! :
            throw new InvalidOperationException($"Configure {nome} por variável de ambiente ou User Secrets.");
}
