using ConexaoSolidaria.Api.Infraestrutura;
using MySqlConnector;

namespace ConexaoSolidaria.Api.Campanhas;

public sealed class CampanhasMySql(Bancos bancos) : ICampanhas
{
    public async Task<long> CriarAsync(DadosCampanha dados, long idGestor, CancellationToken ct)
    {
        await using var conexao = bancos.Arrecadacao();
        await conexao.OpenAsync(ct);
        await using var comando = conexao.CreateCommand();
        comando.CommandText = """
            INSERT INTO Campanha (Titulo, Descricao, DataInicio, DataFim, MetaFinanceira, Status, IdGestor)
            VALUES (@titulo, @descricao, @inicio, @fim, @meta, @status, @gestor)
            """;
        Preencher(comando, dados);
        comando.Parameters.AddWithValue("@gestor", idGestor);
        await comando.ExecuteNonQueryAsync(ct);
        return comando.LastInsertedId;
    }

    public async Task<bool> EditarAsync(long id, DadosCampanha dados, CancellationToken ct)
    {
        await using var conexao = bancos.Arrecadacao();
        await conexao.OpenAsync(ct);
        await using var comando = conexao.CreateCommand();
        comando.CommandText = """
            UPDATE Campanha SET Titulo=@titulo, Descricao=@descricao, DataInicio=@inicio,
                DataFim=@fim, MetaFinanceira=@meta, Status=@status
            WHERE IdCampanha=@id AND Status='Ativa'
            """;
        Preencher(comando, dados);
        comando.Parameters.AddWithValue("@id", id);
        return await comando.ExecuteNonQueryAsync(ct) == 1;
    }

    private static void Preencher(MySqlCommand comando, DadosCampanha dados)
    {
        comando.Parameters.AddWithValue("@titulo", dados.Titulo.Trim());
        comando.Parameters.AddWithValue("@descricao", dados.Descricao.Trim());
        comando.Parameters.AddWithValue("@inicio", dados.DataInicio.UtcDateTime);
        comando.Parameters.AddWithValue("@fim", dados.DataFim.UtcDateTime);
        comando.Parameters.AddWithValue("@meta", dados.MetaFinanceira);
        comando.Parameters.AddWithValue("@status", dados.Status.ToString());
    }

    public async Task<PeriodoCampanha?> ConsultarAsync(long id, CancellationToken ct)
    {
        await using var conexao = bancos.Arrecadacao();
        await conexao.OpenAsync(ct);
        await using var comando = conexao.CreateCommand();
        comando.CommandText = "SELECT Status, DataInicio, DataFim FROM Campanha WHERE IdCampanha=@id";
        comando.Parameters.AddWithValue("@id", id);
        await using var leitor = await comando.ExecuteReaderAsync(ct);
        return await leitor.ReadAsync(ct)
            ? new PeriodoCampanha(Enum.Parse<StatusCampanha>(leitor.GetString(0)), leitor.GetDateTime(1), leitor.GetDateTime(2))
            : null;
    }

    public async Task<IReadOnlyList<CampanhaPublica>> ListarAtivasAsync(CancellationToken ct)
    {
        await using var conexao = bancos.Arrecadacao();
        await conexao.OpenAsync(ct);
        await using var comando = conexao.CreateCommand();
        comando.CommandText = """
            SELECT IdCampanha, Titulo, MetaFinanceira, TotalArrecadado
            FROM Campanha WHERE Status='Ativa' ORDER BY IdCampanha
            """;
        await using var leitor = await comando.ExecuteReaderAsync(ct);
        List<CampanhaPublica> campanhas = [];
        while (await leitor.ReadAsync(ct))
            campanhas.Add(new(leitor.GetInt64(0), leitor.GetString(1), leitor.GetDecimal(2), leitor.GetDecimal(3)));
        return campanhas;
    }
}
