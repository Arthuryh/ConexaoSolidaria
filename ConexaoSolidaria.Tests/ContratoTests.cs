using System.Text.Json;
using ConexaoSolidaria.Contracts;

namespace ConexaoSolidaria.Tests;

public class ContratoTests
{
    [Fact]
    public void EventoV1PreservaChaveEValor()
    {
        var evento = new DoacaoRecebidaEvent(Guid.NewGuid(), 1, 2, 50.01m);
        var json = JsonSerializer.Serialize(evento, JsonSerializerOptions.Web);
        Assert.Contains("\"valorDoacao\":50.01", json);
        Assert.Equal(evento, JsonSerializer.Deserialize<DoacaoRecebidaEvent>(json, JsonSerializerOptions.Web));
        Assert.True(evento.Valido());
        Assert.False((evento with { IdDoacao = Guid.Empty }).Valido());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-10")]
    [InlineData("1.001")]
    [InlineData("10000000000000000")]
    public void RejeitaValorForaDeDecimalPositivoComCentavos(string valor) =>
        Assert.False(Dinheiro.Valido(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture)));
}
