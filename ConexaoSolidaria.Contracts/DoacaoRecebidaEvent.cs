namespace ConexaoSolidaria.Contracts;

// v1: JSON camelCase, dinheiro em reais, chaves numéricas positivas.
public sealed record DoacaoRecebidaEvent(Guid IdDoacao, long IdCampanha, long IdDoador, decimal ValorDoacao)
{
    public bool Valido() => IdDoacao != Guid.Empty && IdCampanha > 0 && IdDoador > 0
        && Dinheiro.Valido(ValorDoacao);
}

public static class Dinheiro
{
    public static bool Valido(decimal valor) =>
        valor is > 0 and <= 9999999999999999.99m && decimal.Round(valor, 2) == valor;
}
