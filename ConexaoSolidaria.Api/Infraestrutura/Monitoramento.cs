using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ConexaoSolidaria.Api.Infraestrutura;

public sealed class SaudeMySql(Bancos bancos) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext contexto, CancellationToken ct)
    {
        await using var identidade = bancos.Identidade();
        await using var arrecadacao = bancos.Arrecadacao();
        await identidade.OpenAsync(ct);
        await arrecadacao.OpenAsync(ct);
        return HealthCheckResult.Healthy();
    }
}

public static class Monitoramento
{
    public static void MapearMonitoramento(this WebApplication app)
    {
        long requisicoes = 0;
        app.Use(async (contexto, proximo) =>
        {
            if (contexto.Request.Path.StartsWithSegments("/api"))
                Interlocked.Increment(ref requisicoes);
            await proximo();
        });
        app.MapHealthChecks("/health");
        app.MapGet("/metrics", () => Results.Text(
            "# HELP conexao_http_requisicoes_total Requisicoes HTTP em /api desde o inicio do processo.\n" +
            "# TYPE conexao_http_requisicoes_total counter\n" +
            $"conexao_http_requisicoes_total {Interlocked.Read(ref requisicoes)}\n",
            "text/plain; version=0.0.4; charset=utf-8"));
    }
}
