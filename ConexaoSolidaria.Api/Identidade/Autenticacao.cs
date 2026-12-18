using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ConexaoSolidaria.Api.Infraestrutura;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace ConexaoSolidaria.Api.Identidade;

public sealed class Autenticacao(IConfiguration config, TimeProvider relogio)
{
    private const string Emissor = "ConexaoSolidaria.Api";
    private const string Audiencia = "ConexaoSolidaria";
    private readonly SymmetricSecurityKey chave = new(Encoding.UTF8.GetBytes(config.Exigir("JWT_CHAVE")));

    public void Configurar(JwtBearerOptions opcoes)
    {
        if (chave.KeySize < 256)
            throw new InvalidOperationException("JWT_CHAVE precisa de pelo menos 32 bytes.");

        opcoes.MapInboundClaims = false;
        opcoes.IncludeErrorDetails = false;
        opcoes.TokenValidationParameters = new()
        {
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = chave,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = true,
            ValidIssuer = Emissor,
            ValidateAudience = true,
            ValidAudience = Audiencia,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
        opcoes.Events = new JwtBearerEvents
        {
            OnTokenValidated = contexto =>
            {
                if (!long.TryParse(contexto.Principal?.FindFirstValue("sub"), out var id) || id <= 0)
                    contexto.Fail("Identificador inválido.");
                return Task.CompletedTask;
            }
        };
    }

    public string Emitir(Usuario usuario)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        var token = new JwtSecurityToken(Emissor, Audiencia,
            [new Claim("sub", usuario.IdUsuario.ToString(CultureInfo.InvariantCulture)), new Claim("role", usuario.Perfil)],
            notBefore: agora, expires: agora.AddMinutes(30),
            signingCredentials: new SigningCredentials(chave, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
