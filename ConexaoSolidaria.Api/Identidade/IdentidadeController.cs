using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ConexaoSolidaria.Api.Identidade;

[ApiController]
[Route("api")]
public sealed class IdentidadeController(IUsuarios usuarios, IPasswordHasher<Usuario> hasher,
    Autenticacao autenticacao) : ControllerBase
{
    [HttpPost("doadores")]
    public async Task<IActionResult> Cadastrar(Cadastro dados, CancellationToken ct)
    {
        var usuario = new Usuario(0, dados.Email.Trim().ToLowerInvariant(), "", Perfis.Doador);
        var cpf = dados.Cpf.Replace(".", "").Replace("-", "");
        var id = await usuarios.InserirAsync(usuario with { SenhaHash = hasher.HashPassword(usuario, dados.Senha) },
            dados.NomeCompleto.Trim(), cpf, ct);
        return id is null ? Conflict("E-mail já cadastrado.") : StatusCode(201, new { idUsuario = id });
    }

    [HttpPost("auth/login")]
    public async Task<IActionResult> Entrar(Credenciais dados, CancellationToken ct)
    {
        var usuario = await usuarios.BuscarAsync(dados.Email.Trim().ToLowerInvariant(), ct);
        if (usuario is null || hasher.VerifyHashedPassword(usuario, usuario.SenhaHash, dados.Senha)
            == PasswordVerificationResult.Failed)
            return Unauthorized();

        return Ok(new { token = autenticacao.Emitir(usuario) });
    }
}

public static class IdentidadeAtual
{
    public static long IdUsuario(this ClaimsPrincipal usuario) =>
        long.Parse(usuario.FindFirstValue("sub")!, System.Globalization.CultureInfo.InvariantCulture);
}
