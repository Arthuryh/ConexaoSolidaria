using ConexaoSolidaria.Contracts;
using MySqlConnector;

namespace ConexaoSolidaria.Worker;

internal sealed class TransacaoMySql(MySqlConnection conexao, MySqlTransaction transacao) : ITransacaoDoacao
{
    public static async Task<ITransacaoDoacao> AbrirAsync(MySqlDataSource dados, CancellationToken ct)
    {
        var conexao = await dados.OpenConnectionAsync(ct);
        try
        {
            return new TransacaoMySql(conexao, await conexao.BeginTransactionAsync(ct));
        }
        catch
        {
            await conexao.DisposeAsync();
            throw;
        }
    }

    public async Task<bool> RegistrarSeNovaAsync(DoacaoRecebidaEvent doacao, CancellationToken ct)
    {
        // A API já verificou o prazo. Serializar por campanha antes de a FK obter bloqueio compartilhado.
        await using var comando = new MySqlCommand(
            "SELECT IdCampanha FROM Campanha WHERE IdCampanha = @campanha FOR UPDATE", conexao, transacao);
        comando.Parameters.AddWithValue("@campanha", doacao.IdCampanha);
        if (await comando.ExecuteScalarAsync(ct) is null)
            throw new InvalidDataException("Campanha inexistente.");

        comando.CommandText = """
            INSERT INTO DoacaoProcessada (IdDoacao, IdCampanha, IdDoador, ValorDoacao, ProcessadaEm)
            VALUES (@id, @campanha, @doador, @valor, UTC_TIMESTAMP(6))
            """;
        comando.Parameters.AddWithValue("@id", doacao.IdDoacao.ToString("D"));
        comando.Parameters.AddWithValue("@doador", doacao.IdDoador);
        comando.Parameters.AddWithValue("@valor", doacao.ValorDoacao);
        try
        {
            await comando.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (MySqlException erro) when (erro.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            comando.CommandText = """
                SELECT 1 FROM DoacaoProcessada
                WHERE IdDoacao = @id AND IdCampanha = @campanha AND IdDoador = @doador AND ValorDoacao = @valor
                FOR SHARE
                """;
            if (await comando.ExecuteScalarAsync(ct) is null)
                throw new InvalidDataException("IdDoacao já usado com outros dados.");
            return false;
        }
    }

    public async Task SomarAsync(long idCampanha, decimal valor, CancellationToken ct)
    {
        await using var comando = new MySqlCommand("""
            UPDATE Campanha SET TotalArrecadado = TotalArrecadado + @valor
            WHERE IdCampanha = @campanha
            """, conexao, transacao);
        comando.Parameters.AddWithValue("@valor", valor);
        comando.Parameters.AddWithValue("@campanha", idCampanha);
        if (await comando.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidDataException("Não foi possível atualizar a campanha.");
    }

    public Task ConfirmarAsync(CancellationToken ct) => transacao.CommitAsync(ct);

    public async ValueTask DisposeAsync()
    {
        // O descarte da transação sem commit desfaz inclusive o INSERT da doação.
        try
        {
            await transacao.DisposeAsync();
        }
        finally
        {
            await conexao.DisposeAsync();
        }
    }
}
