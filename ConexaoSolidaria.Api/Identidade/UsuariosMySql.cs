using ConexaoSolidaria.Api.Infraestrutura;
using MySqlConnector;

namespace ConexaoSolidaria.Api.Identidade;

public sealed class UsuariosMySql(Bancos bancos) : IUsuarios
{
    public async Task<Usuario?> BuscarAsync(string email, CancellationToken ct)
    {
        await using var conexao = bancos.Identidade();
        await conexao.OpenAsync(ct);
        await using var comando = conexao.CreateCommand();
        comando.CommandText = "SELECT IdUsuario, Email, SenhaHash, Perfil FROM Usuario WHERE Email = @email";
        comando.Parameters.AddWithValue("@email", email);
        await using var leitor = await comando.ExecuteReaderAsync(ct);
        return await leitor.ReadAsync(ct)
            ? new Usuario(leitor.GetInt64(0), leitor.GetString(1), leitor.GetString(2), leitor.GetString(3))
            : null;
    }

    public async Task<long?> InserirAsync(Usuario usuario, string nome, string? cpf, CancellationToken ct)
    {
        await using var conexao = bancos.Identidade();
        await conexao.OpenAsync(ct);
        await using var comando = conexao.CreateCommand();
        comando.CommandText = """
            INSERT INTO Usuario (NomeCompleto, Email, CPF, SenhaHash, Perfil)
            VALUES (@nome, @email, @cpf, @hash, @perfil)
            """;
        comando.Parameters.AddWithValue("@nome", nome);
        comando.Parameters.AddWithValue("@email", usuario.Email);
        comando.Parameters.AddWithValue("@cpf", cpf);
        comando.Parameters.AddWithValue("@hash", usuario.SenhaHash);
        comando.Parameters.AddWithValue("@perfil", usuario.Perfil);
        try
        {
            await comando.ExecuteNonQueryAsync(ct);
            return comando.LastInsertedId;
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            return null;
        }
    }
}
