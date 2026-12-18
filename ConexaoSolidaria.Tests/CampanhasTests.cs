using ConexaoSolidaria.Api.Campanhas;

namespace ConexaoSolidaria.Tests;

public sealed class CampanhasTests
{
    private static readonly DateTimeOffset Agora = new(2030, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly DadosCampanha campanha = new("Livros", "Acervo escolar", Agora, Agora.AddDays(1), 300m,
        StatusCampanha.Ativa);

    [Fact]
    public void ValidacaoDeMetaEDatas()
    {
        Assert.Null(campanha.Validar(Agora, true));
        Assert.NotNull((campanha with { MetaFinanceira = 0 }).Validar(Agora, true));
        Assert.NotNull((campanha with { MetaFinanceira = 0.001m }).Validar(Agora, false));
        Assert.NotNull((campanha with { DataFim = Agora }).Validar(Agora, true));
        Assert.NotNull(campanha.Validar(Agora.AddDays(2), true));
    }

    [Theory]
    [InlineData(StatusCampanha.Ativa, -1, false)]
    [InlineData(StatusCampanha.Ativa, 0, true)]
    [InlineData(StatusCampanha.Ativa, 1, true)]
    [InlineData(StatusCampanha.Ativa, 24, false)]
    [InlineData(StatusCampanha.Ativa, 25, false)]
    [InlineData(StatusCampanha.Cancelada, 1, false)]
    [InlineData(StatusCampanha.Concluida, 1, false)]
    public void DoacaoExigeCampanhaAberta(StatusCampanha status, int horas, bool permitido)
    {
        var periodo = new PeriodoCampanha(status, campanha.DataInicio, campanha.DataFim);
        Assert.Equal(permitido, periodo.AceitaDoacao(Agora.AddHours(horas)));
    }
}
