using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using ConexaoSolidaria.Contracts;

namespace ConexaoSolidaria.Api.Campanhas;

public enum StatusCampanha { Ativa, Concluida, Cancelada }

public sealed record DadosCampanha(
    [Required, StringLength(180)] string Titulo,
    [Required, StringLength(10000)] string Descricao,
    [property: JsonRequired] DateTimeOffset DataInicio,
    [property: JsonRequired] DateTimeOffset DataFim,
    [property: JsonRequired] decimal MetaFinanceira,
    [property: JsonRequired] StatusCampanha Status)
{
    public string? Validar(DateTimeOffset agora, bool criacao)
    {
        if (!Dinheiro.Valido(MetaFinanceira))
            return "Informe uma meta positiva com até duas casas decimais.";
        if (DataInicio.Year < 1000 || DataFim <= DataInicio)
            return "O fim precisa ser posterior ao início.";
        if (criacao && DataFim < agora)
            return "O término da campanha não pode estar no passado.";
        return null;
    }
}

public sealed record PeriodoCampanha(StatusCampanha Status, DateTimeOffset DataInicio, DateTimeOffset DataFim)
{
    public bool AceitaDoacao(DateTimeOffset agora) =>
        Status == StatusCampanha.Ativa && agora >= DataInicio && agora < DataFim;
}

public sealed record CampanhaPublica(long IdCampanha, string Titulo, decimal MetaFinanceira, decimal TotalArrecadado);

public interface ICampanhas
{
    Task<long> CriarAsync(DadosCampanha dados, long idGestor, CancellationToken ct);
    Task<bool> EditarAsync(long id, DadosCampanha dados, CancellationToken ct);
    Task<PeriodoCampanha?> ConsultarAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<CampanhaPublica>> ListarAtivasAsync(CancellationToken ct);
}
