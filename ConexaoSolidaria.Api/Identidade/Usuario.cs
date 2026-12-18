using System.ComponentModel.DataAnnotations;

namespace ConexaoSolidaria.Api.Identidade;

public static class Perfis
{
    public const string Doador = "Doador";
    public const string Gestor = "GestorONG";
}

public sealed record Cadastro(
    [Required, StringLength(180), RegularExpression(@"\s*\S+\s+\S.*")] string NomeCompleto,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, RegularExpression(@"([0-9]{11}|[0-9]{3}\.[0-9]{3}\.[0-9]{3}-[0-9]{2})")] string Cpf,
    [Required, StringLength(128, MinimumLength = 8)] string Senha);

public sealed record Credenciais(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128)] string Senha);

public sealed record Usuario(long IdUsuario, string Email, string SenhaHash, string Perfil);

public interface IUsuarios
{
    Task<Usuario?> BuscarAsync(string email, CancellationToken ct);
    Task<long?> InserirAsync(Usuario usuario, string nome, string? cpf, CancellationToken ct);
}
