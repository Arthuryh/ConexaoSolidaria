using ConexaoSolidaria.Api.Identidade;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ConexaoSolidaria.Api.Campanhas;

[ApiController]
[Route("api/campanhas")]
[Authorize(Roles = Perfis.Gestor)]
public sealed class CampanhasController(ICampanhas campanhas, TimeProvider relogio) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Criar(DadosCampanha dados, CancellationToken ct)
    {
        if (dados.Validar(relogio.GetUtcNow(), criacao: true) is { } erro)
            return BadRequest(erro);
        var idCampanha = await campanhas.CriarAsync(dados, User.IdUsuario(), ct);
        return StatusCode(201, new { idCampanha });
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Editar(long id, DadosCampanha dados, CancellationToken ct)
    {
        if (dados.Validar(relogio.GetUtcNow(), criacao: false) is { } erro)
            return BadRequest(erro);
        if (await campanhas.EditarAsync(id, dados, ct)) return NoContent();
        return await campanhas.ConsultarAsync(id, ct) is null
            ? NotFound() : Conflict("Campanhas concluídas ou canceladas não podem ser editadas.");
    }

    [AllowAnonymous]
    [HttpGet]
    public Task<IReadOnlyList<CampanhaPublica>> Painel(CancellationToken ct) => campanhas.ListarAtivasAsync(ct);
}
