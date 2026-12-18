using System.Net;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ConexaoSolidaria.Api.Identidade;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ConexaoSolidaria.Tests;

public sealed class ApiTests
{
    private sealed class UsuariosTeste : IUsuarios
    {
        public readonly Dictionary<string, Usuario> Dados = new();

        public Task<Usuario?> BuscarAsync(string email, CancellationToken ct) =>
            Task.FromResult(Dados.GetValueOrDefault(email));

        public Task<long?> InserirAsync(Usuario usuario, string nome, string? cpf, CancellationToken ct)
        {
            long id = Dados.Count + 1;
            return Task.FromResult<long?>(Dados.TryAdd(usuario.Email, usuario with { IdUsuario = id }) ? id : null);
        }
    }

    private const string Email = "ana@example.org";
    private static readonly string Senha = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private static readonly Cadastro Doador = new("Ana Souza", Email, "000.000.000-00", Senha);
    private readonly UsuariosTeste usuarios = new();
    private readonly string chave = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private WebApplicationFactory<IdentidadeController> Servidor() =>
        new WebApplicationFactory<IdentidadeController>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("GESTOR_EMAIL", "gestor@example.org");
            builder.UseSetting("GESTOR_SENHA", Senha);
            builder.UseSetting("JWT_CHAVE", chave);
            builder.ConfigureServices(servicos => servicos.AddSingleton<IUsuarios>(usuarios));
        });

    [Fact]
    public async Task CadastroValidaDadosNaoAceitaPerfilEProtegeSenha()
    {
        using var servidor = Servidor();
        using var http = servidor.CreateClient();
        const string url = "/api/doadores";
        foreach (var invalido in new[] { Doador with { Cpf = "123" }, Doador with { Email = "sem-arroba" },
            Doador with { NomeCompleto = " " }, Doador with { Senha = "curta" } })
            Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(url, invalido)).StatusCode);

        var elevacao = new { Doador.NomeCompleto, Doador.Email, Doador.Cpf, Doador.Senha, perfil = Perfis.Gestor };
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(url, elevacao)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync(url, Doador)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await http.PostAsJsonAsync(url, Doador with { Email = Email.ToUpperInvariant() })).StatusCode);
        Assert.Equal(Perfis.Doador, usuarios.Dados[Email].Perfil);
        Assert.NotEqual(Senha, usuarios.Dados[Email].SenhaHash);
    }

    [Fact]
    public async Task JwtAssinadoExigeEmissorAudienciaValidadeEIdentificador()
    {
        using var servidor = Servidor();
        using var http = servidor.CreateClient();
        var credencial = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(chave)),
            SecurityAlgorithms.HmacSha256);
        async Task<HttpStatusCode> Enviar(string emissor = "ConexaoSolidaria.Api", string audiencia = "ConexaoSolidaria",
            string sub = "1", int minutos = 10)
        {
            var token = new JwtSecurityToken(emissor, audiencia,
                [new Claim("sub", sub), new Claim("role", Perfis.Gestor)],
                expires: DateTime.UtcNow.AddMinutes(minutos), signingCredentials: credencial);
            http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
            return (await http.PostAsJsonAsync("/api/campanhas", new { })).StatusCode;
        }
        // Controle: com JWT correto, o corpo vazio chega à validação do MVC.
        Assert.Equal(HttpStatusCode.BadRequest, await Enviar());
        Assert.Equal(HttpStatusCode.Unauthorized, await Enviar(emissor: "Outro"));
        Assert.Equal(HttpStatusCode.Unauthorized, await Enviar(audiencia: "Outra"));
        Assert.Equal(HttpStatusCode.Unauthorized, await Enviar(minutos: -1));
        Assert.Equal(HttpStatusCode.Unauthorized, await Enviar(sub: "0"));
    }

    [Fact]
    public async Task JwtDistingueCredenciaisInvalidasDePerfilInsuficiente()
    {
        using var servidor = Servidor();
        using var http = servidor.CreateClient();
        const string url = "/api/campanhas";
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsJsonAsync(url, new { })).StatusCode);
        (await http.PostAsJsonAsync("/api/doadores", Doador)).EnsureSuccessStatusCode();
        var falha = await http.PostAsJsonAsync("/api/auth/login", new Credenciais(Email, "outra"));
        Assert.Equal(HttpStatusCode.Unauthorized, falha.StatusCode);
        var login = await http.PostAsJsonAsync("/api/auth/login", new Credenciais(Email, Senha));
        var jwt = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync(url, new { })).StatusCode);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt + "adulterado");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsJsonAsync(url, new { })).StatusCode);
    }
}
