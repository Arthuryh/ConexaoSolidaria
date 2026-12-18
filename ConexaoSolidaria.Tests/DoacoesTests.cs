using System.Security.Claims;
using ConexaoSolidaria.Api.Campanhas;
using ConexaoSolidaria.Api.Doacoes;
using ConexaoSolidaria.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ConexaoSolidaria.Tests;

public sealed class DoacoesTests
{
    [Theory]
    [InlineData(StatusCampanha.Cancelada, false, 409)]
    [InlineData(StatusCampanha.Concluida, false, 409)]
    [InlineData(StatusCampanha.Ativa, true, 503)]
    [InlineData(StatusCampanha.Ativa, false, 202)]
    public async Task RevalidaAntesDePublicarEAguardaConfirmacao(StatusCampanha estadoNoEnvio,
        bool falha, int esperado)
    {
        var campanhas = new CampanhasTeste();
        var produtor = new ProdutorTeste(campanhas, estadoNoEnvio, falha);
        var controller = new DoacoesController(campanhas, produtor, TimeProvider.System)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "34")]))
                }
            }
        };
        var resposta = await controller.Enviar(new IntencaoDoacao(10, 50m), default);
        Assert.Equal(esperado, Assert.IsAssignableFrom<ObjectResult>(resposta).StatusCode);
        if (esperado == 409) Assert.Null(produtor.Enviado);
        else Assert.True(produtor.Enviado is { IdDoador: 34, IdCampanha: 10, ValorDoacao: 50m });
    }

    private sealed class ProdutorTeste(CampanhasTeste campanhas, StatusCampanha estadoNoEnvio, bool falha)
        : IPublicador
    {
        public DoacaoRecebidaEvent? Enviado { get; private set; }

        public async Task<ResultadoPublicacao> PublicarAsync(DoacaoRecebidaEvent evento,
            Func<CancellationToken, Task<bool>> revalidar, CancellationToken ct)
        {
            campanhas.Estado = estadoNoEnvio;
            if (!await revalidar(ct)) return ResultadoPublicacao.Recusada;
            Enviado = evento;
            return falha ? ResultadoPublicacao.SemConfirmacao : ResultadoPublicacao.Confirmada;
        }
    }

    private sealed class CampanhasTeste : ICampanhas
    {
        public StatusCampanha Estado { get; set; } = StatusCampanha.Ativa;

        public Task<PeriodoCampanha?> ConsultarAsync(long id, CancellationToken ct) =>
            Task.FromResult<PeriodoCampanha?>(new(Estado, DateTimeOffset.MinValue, DateTimeOffset.MaxValue));

        public Task<long> CriarAsync(DadosCampanha dados, long idGestor, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> EditarAsync(long id, DadosCampanha dados, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<CampanhaPublica>> ListarAtivasAsync(CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
