using System.Text;
using System.Text.Json;
using ConexaoSolidaria.Contracts;
using ConexaoSolidaria.Worker;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConexaoSolidaria.Tests.Worker;

public sealed class ProcessadorDoacoesTests
{
    private static readonly DoacaoRecebidaEvent Doacao = new(Guid.NewGuid(), 7, 23, 50m);
    private static byte[] Corpo(DoacaoRecebidaEvent doacao) =>
        JsonSerializer.SerializeToUtf8Bytes(doacao, JsonSerializerOptions.Web);

    [Fact]
    public async Task ReentregaConfirmaSemSomarDuasVezes()
    {
        var banco = new BancoEmMemoria();
        var processador = banco.CriarProcessador();
        Assert.Equal(100m, banco.Total);
        Assert.True(await processador.ProcessarAsync(Corpo(Doacao), default));
        Assert.Equal(150m, banco.Total);
        Assert.True(await processador.ProcessarAsync(Corpo(Doacao), default));
        Assert.Equal(150m, banco.Total);
        Assert.Single(banco.Registros);
        Assert.Equal(2, banco.Confirmacoes);
    }

    [Fact]
    public async Task OutraIntencaoComMesmoValorSomaOutraVez()
    {
        var banco = new BancoEmMemoria();
        var processador = banco.CriarProcessador();
        Assert.True(await processador.ProcessarAsync(Corpo(Doacao), default));
        var outra = Doacao with { IdDoacao = Guid.NewGuid() };
        Assert.True(await processador.ProcessarAsync(Corpo(outra), default));
        Assert.Equal(200m, banco.Total);
        Assert.Equal(2, banco.Registros.Count);
    }

    [Theory]
    [InlineData("invalido")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"idDoacao":"dac96ef4-ab56-41e2-8d62-31820eccc716","idCampanha":7,"idDoador":23,"valorDoacao":-1}""")]
    public async Task RejeitaMensagemInvalidaSemAbrirTransacao(string mensagem)
    {
        var banco = new BancoEmMemoria();
        Assert.False(await banco.CriarProcessador().ProcessarAsync(Encoding.UTF8.GetBytes(mensagem), default));
        Assert.Equal(0, banco.Tentativas);
    }

    [Fact]
    public async Task FalhaPermanenteNaoConfirmaNemRepete()
    {
        var banco = new BancoEmMemoria { FalhaNaSoma = new InvalidDataException() };
        Assert.False(await banco.CriarProcessador().ProcessarAsync(Corpo(Doacao), default));
        Assert.Equal(1, banco.Tentativas);
        Assert.Empty(banco.Registros);
        Assert.Equal(100m, banco.Total);
    }

    [Theory]
    [InlineData(1, 2, true)]
    [InlineData(3, 3, false)]
    public async Task FalhaTransitoriaNoCommitRepeteTransacaoInteiraAteOLimite(
        int falhas, int tentativas, bool confirmar)
    {
        var banco = new BancoEmMemoria { FalhasNoCommit = falhas };
        Assert.Equal(confirmar, await banco.CriarProcessador().ProcessarAsync(Corpo(Doacao), default));
        Assert.Equal(tentativas, banco.Tentativas);
        Assert.Equal(confirmar ? 1 : 0, banco.Confirmacoes);
        Assert.Equal(confirmar ? 150m : 100m, banco.Total);
    }

    [Fact]
    public async Task CancelamentoDeixaMensagemSemConfirmarOuRejeitar()
    {
        var banco = new BancoEmMemoria();
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            banco.CriarProcessador().ProcessarAsync(Corpo(Doacao), cancelamento.Token));
        Assert.Equal(0, banco.Tentativas);
    }

    private sealed class BancoEmMemoria
    {
        public HashSet<Guid> Registros { get; } = [];
        public decimal Total { get; private set; } = 100m;
        public int Tentativas { get; private set; }
        public int Confirmacoes { get; private set; }
        public Exception? FalhaNaSoma { get; init; }
        public int FalhasNoCommit { get; init; }

        public ProcessadorDoacoes CriarProcessador() => new(_ =>
        {
            Tentativas++;
            return Task.FromResult<ITransacaoDoacao>(new Transacao(this));
        }, NullLogger<ProcessadorDoacoes>.Instance);

        private sealed class Transacao(BancoEmMemoria banco) : ITransacaoDoacao
        {
            private Guid _id;
            private decimal _incremento;

            public Task<bool> RegistrarSeNovaAsync(DoacaoRecebidaEvent doacao, CancellationToken ct)
            {
                _id = doacao.IdDoacao;
                return Task.FromResult(!banco.Registros.Contains(_id));
            }

            public Task SomarAsync(long idCampanha, decimal valor, CancellationToken ct)
            {
                if (banco.FalhaNaSoma is not null)
                    throw banco.FalhaNaSoma;
                _incremento += valor;
                return Task.CompletedTask;
            }

            public Task ConfirmarAsync(CancellationToken ct)
            {
                if (banco.Tentativas <= banco.FalhasNoCommit)
                    throw new TimeoutException();
                banco.Registros.Add(_id);
                banco.Total += _incremento;
                banco.Confirmacoes++;
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
