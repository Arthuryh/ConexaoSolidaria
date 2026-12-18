using System.Text.Json;
using ConexaoSolidaria.Contracts;
using ConexaoSolidaria.Worker;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;

namespace ConexaoSolidaria.Tests.Worker;

public sealed class ConcorrenciaMySqlTests
{
    [FactMySql]
    public async Task ReentregasSimultaneasSomamUmaVezPorIdERevertemFalhaNaSoma()
    {
        var campanha = await CriarCampanhaEncerradaAsync();
        await using var dados = new MySqlDataSource(Conexao("worker", "MYSQL_WORKER_PASSWORD"));
        var processador = new ProcessadorDoacoes(ct => TransacaoMySql.AbrirAsync(dados, ct),
            NullLogger<ProcessadorDoacoes>.Instance);
        Task<bool> Processar(DoacaoRecebidaEvent evento) =>
            processador.ProcessarAsync(JsonSerializer.SerializeToUtf8Bytes(evento, JsonSerializerOptions.Web), default);

        var doacao = new DoacaoRecebidaEvent(Guid.NewGuid(), campanha, 1, 50m);
        Assert.True(await Processar(doacao with { IdDoacao = Guid.NewGuid(), ValorDoacao = 100m }));
        await ConferirAsync(dados, campanha, 100m, 1);
        Assert.True(await Processar(doacao));
        await ConferirAsync(dados, campanha, 150m, 2);
        Assert.True(await Processar(doacao));
        Assert.False(await Processar(doacao with { ValorDoacao = 51m }));
        await ConferirAsync(dados, campanha, 150m, 2);

        // Os 8 eventos são entregues em duplicata por 16 transações liberadas juntas.
        var inicio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var eventos = Enumerable.Range(1, 8)
            .Select(i => new DoacaoRecebidaEvent(Guid.NewGuid(), campanha, i, 1.25m))
            .ToArray();
        var entregas = eventos.Concat(eventos).Select(async evento =>
        {
            await inicio.Task;
            return await Processar(evento);
        }).ToArray();
        inicio.SetResult();
        Assert.All(await Task.WhenAll(entregas), confirmada => Assert.True(confirmada));
        await ConferirAsync(dados, campanha, 160m, 10);

        // O valor cabe no registro individual, mas o acréscimo ao total excede DECIMAL(18,2).
        var excedente = doacao with { IdDoacao = Guid.NewGuid(), ValorDoacao = 9999999999999999.99m };
        await using (var transacao = await TransacaoMySql.AbrirAsync(dados, default))
        {
            Assert.True(await transacao.RegistrarSeNovaAsync(excedente, default));
            var erro = await Assert.ThrowsAsync<MySqlException>(
                () => transacao.SomarAsync(campanha, excedente.ValorDoacao, default));
            Assert.Equal(1264, erro.Number);
        }
        await ConferirAsync(dados, campanha, 160m, 10);
    }

    private static string Conexao(string usuario, string variavelSenha) => new MySqlConnectionStringBuilder
    {
        Server = Environment.GetEnvironmentVariable("MYSQL_HOST") ?? "127.0.0.1",
        Port = uint.Parse(Environment.GetEnvironmentVariable("MYSQL_PORT") ?? "3306"),
        Database = "Arrecadacao",
        UserID = usuario,
        Password = Environment.GetEnvironmentVariable(variavelSenha)
            ?? throw new InvalidOperationException($"Defina {variavelSenha} no ambiente de teste.")
    }.ConnectionString;

    private static async Task<long> CriarCampanhaEncerradaAsync()
    {
        // A campanha isolada não aparece no painel. Os eventos aceitos no prazo continuam processáveis.
        await using var conexao = new MySqlConnection(Conexao("api", "MYSQL_API_PASSWORD"));
        await conexao.OpenAsync();
        await using var comando = new MySqlCommand("""
            INSERT INTO Campanha (Titulo, Descricao, DataInicio, DataFim, MetaFinanceira, Status, IdGestor)
            VALUES ('Teste de concorrência', 'Campanha fictícia do xUnit', UTC_TIMESTAMP() - INTERVAL 2 DAY,
                    UTC_TIMESTAMP() - INTERVAL 1 DAY, 200, 'Concluida', 1)
            """, conexao);
        await comando.ExecuteNonQueryAsync();
        return comando.LastInsertedId;
    }

    private static async Task ConferirAsync(MySqlDataSource dados, long campanha, decimal total, long quantidade)
    {
        await using var conexao = await dados.OpenConnectionAsync();
        await using var comando = new MySqlCommand("""
            SELECT c.TotalArrecadado, COUNT(d.IdDoacao), SUM(d.ValorDoacao)
              FROM Campanha c LEFT JOIN DoacaoProcessada d ON d.IdCampanha = c.IdCampanha
             WHERE c.IdCampanha = @id
             GROUP BY c.IdCampanha, c.TotalArrecadado
            """, conexao);
        comando.Parameters.AddWithValue("@id", campanha);
        await using var consulta = await comando.ExecuteReaderAsync();
        Assert.True(await consulta.ReadAsync());
        Assert.Equal(total, consulta.GetDecimal(0));
        Assert.Equal(quantidade, consulta.GetInt64(1));
        Assert.Equal(total, consulta.GetDecimal(2));
    }

    private sealed class FactMySqlAttribute : FactAttribute
    {
        public FactMySqlAttribute()
        {
            if (Environment.GetEnvironmentVariable("TESTAR_MYSQL") != "1")
                Skip = "Para testar a persistência, defina TESTAR_MYSQL=1 em um ambiente MySQL isolado.";
        }
    }
}
