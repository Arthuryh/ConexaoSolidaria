using ConexaoSolidaria.Contracts;
using ConexaoSolidaria.Worker;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using MySqlConnector;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
if (config["urls"] is null && config["http_ports"] is null)
    builder.WebHost.UseUrls("http://localhost:5043");

string Obrigatorio(string chave) => !string.IsNullOrWhiteSpace(config[chave])
    ? config[chave]!
    : throw new InvalidOperationException($"Configure {chave} antes de iniciar o Worker.");

var banco = new MySqlConnectionStringBuilder
{
    Server = config["MYSQL_HOST"] ?? "localhost",
    Port = config.GetValue("MYSQL_PORT", 3306u),
    UserID = "worker",
    Password = Obrigatorio("MYSQL_WORKER_PASSWORD"),
    Database = "Arrecadacao",
    ConnectionTimeout = 5
};
var fabrica = Mensageria.CriarFabrica(
    config["RABBITMQ_HOST"] ?? "localhost", Obrigatorio("RABBITMQ_DEFAULT_USER"),
    Obrigatorio("RABBITMQ_DEFAULT_PASS"), config.GetValue("RABBITMQ_PORT", 5672));

// O serviço refaz a assinatura tanto em quedas de conexão quanto em cancelamentos do consumidor.
fabrica.AutomaticRecoveryEnabled = false;
builder.Services.AddSingleton(fabrica);
builder.Services.AddSingleton(_ => new MySqlDataSource(banco.ConnectionString));
builder.Services.AddSingleton(servicos =>
{
    var dados = servicos.GetRequiredService<MySqlDataSource>();
    return new ProcessadorDoacoes(ct => TransacaoMySql.AbrirAsync(dados, ct),
        servicos.GetRequiredService<ILogger<ProcessadorDoacoes>>());
});
builder.Services.AddSingleton<Worker>();
builder.Services.AddHostedService(servicos => servicos.GetRequiredService<Worker>());

var app = builder.Build();
app.MapGet("/health", async (Worker worker, MySqlDataSource dados, CancellationToken ct) =>
{
    if (!worker.Consumindo)
        return Results.StatusCode(503);
    try
    {
        await using var conexao = await dados.OpenConnectionAsync(ct);
        return Results.Ok(new { status = "ok" });
    }
    catch (MySqlException)
    {
        return Results.StatusCode(503);
    }
});
await app.RunAsync();
