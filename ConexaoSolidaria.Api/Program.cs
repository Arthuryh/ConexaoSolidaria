using System.Text.Json.Serialization;
using ConexaoSolidaria.Api.Campanhas;
using ConexaoSolidaria.Api.Doacoes;
using ConexaoSolidaria.Api.Identidade;
using ConexaoSolidaria.Api.Infraestrutura;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;

var builder = WebApplication.CreateBuilder(args);
var servicos = builder.Services;
servicos.AddControllers().AddJsonOptions(opcoes =>
{
    opcoes.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    opcoes.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter<StatusCampanha>(allowIntegerValues: false));
});
servicos.AddOpenApi();
servicos.AddSingleton(TimeProvider.System);
servicos.AddSingleton<Bancos>();
servicos.AddSingleton<IUsuarios, UsuariosMySql>();
servicos.AddSingleton<ICampanhas, CampanhasMySql>();
servicos.AddSingleton<IPublicador, PublicadorRabbitMq>();
servicos.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
servicos.AddSingleton<GestorInicial>();
servicos.AddSingleton<Autenticacao>();
servicos.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
servicos.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<Autenticacao>((opcoes, autenticacao) => autenticacao.Configurar(opcoes))
    .ValidateOnStart();
servicos.AddAuthorization();
servicos.AddHealthChecks().AddCheck<SaudeMySql>("mysql");

var app = builder.Build();
await app.Services.GetRequiredService<GestorInicial>().ProvisionarAsync(app.Lifetime.ApplicationStopping);

app.Use(async (contexto, proximo) =>
{
    try
    {
        await proximo();
    }
    catch (MySqlException ex) when (!contexto.Response.HasStarted)
    {
        app.Logger.LogError("Falha no banco de dados. Código {Codigo}", ex.Number);
        await Results.Problem(statusCode: 503, title: "Banco de dados indisponível.").ExecuteAsync(contexto);
    }
});
app.MapearMonitoramento();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapControllers();
app.Run();
