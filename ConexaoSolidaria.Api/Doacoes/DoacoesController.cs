using ConexaoSolidaria.Api.Campanhas;
using ConexaoSolidaria.Api.Identidade;
using ConexaoSolidaria.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ConexaoSolidaria.Api.Doacoes;

public sealed record IntencaoDoacao(long IdCampanha, decimal ValorDoacao);

[ApiController]
[Route("api/doacoes")]
[Authorize(Roles = Perfis.Doador)]
public sealed class DoacoesController(ICampanhas campanhas, IPublicador publicador, TimeProvider relogio)
    : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Enviar(IntencaoDoacao dados, CancellationToken ct)
    {
        if (dados.IdCampanha <= 0 || !Dinheiro.Valido(dados.ValorDoacao))
            return BadRequest("Informe a campanha e um valor positivo com até duas casas decimais.");

        var campanha = await campanhas.ConsultarAsync(dados.IdCampanha, ct);
        if (campanha is null) return NotFound();
        if (!campanha.AceitaDoacao(relogio.GetUtcNow()))
            return Conflict("A campanha não está aberta para doações.");

        var evento = new DoacaoRecebidaEvent(Guid.NewGuid(), dados.IdCampanha, User.IdUsuario(), dados.ValorDoacao);
        async Task<bool> ContinuaAberta(CancellationToken token)
        {
            var atual = await campanhas.ConsultarAsync(dados.IdCampanha, token);
            return atual?.AceitaDoacao(relogio.GetUtcNow()) == true;
        }

        var resultado = await publicador.PublicarAsync(evento, ContinuaAberta, ct);
        if (resultado == ResultadoPublicacao.Recusada)
            return Conflict("A campanha fechou antes da publicação.");
        if (resultado != ResultadoPublicacao.Confirmada)
            return Problem(statusCode: 503, title: "Publicação sem confirmação.",
                extensions: new Dictionary<string, object?> { ["idDoacao"] = evento.IdDoacao });

        return Accepted(new { evento.IdDoacao });
    }
}
