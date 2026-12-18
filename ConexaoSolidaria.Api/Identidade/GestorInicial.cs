using System.ComponentModel.DataAnnotations;
using ConexaoSolidaria.Api.Infraestrutura;
using Microsoft.AspNetCore.Identity;

namespace ConexaoSolidaria.Api.Identidade;

public sealed class GestorInicial(IConfiguration config, IUsuarios usuarios, IPasswordHasher<Usuario> hasher)
{
    public async Task ProvisionarAsync(CancellationToken ct)
    {
        var email = config.Exigir("GESTOR_EMAIL").Trim().ToLowerInvariant();
        var senha = config.Exigir("GESTOR_SENHA");
        if (email.Length > 254 || !new EmailAddressAttribute().IsValid(email) || senha.Length is < 12 or > 128)
            throw new InvalidOperationException("Verifique o e-mail e a senha de 12 a 128 caracteres do gestor.");

        var existente = await usuarios.BuscarAsync(email, ct);
        if (existente is null)
        {
            var gestor = new Usuario(0, email, "", Perfis.Gestor);
            var criado = await usuarios.InserirAsync(gestor with { SenhaHash = hasher.HashPassword(gestor, senha) },
                "Gestor de demonstração", null, ct);
            if (criado.HasValue) return;
            existente = await usuarios.BuscarAsync(email, ct);
        }
        // Outra réplica pode ter inserido o gestor. Nunca promover um doador ou trocar a senha.
        if (existente?.Perfil != Perfis.Gestor)
            throw new InvalidOperationException("O e-mail do gestor já está em uso por outro perfil.");
    }
}
