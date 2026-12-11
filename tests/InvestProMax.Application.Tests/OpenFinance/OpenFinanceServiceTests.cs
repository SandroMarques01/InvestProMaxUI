using FluentAssertions;
using InvestProMax.Application.Common.Exceptions;
using InvestProMax.Application.Common.Interfaces;
using InvestProMax.Application.OpenFinance;
using InvestProMax.Domain.Entidades;
using Moq;
using Xunit;

namespace InvestProMax.Application.Tests.OpenFinance;

public class OpenFinanceServiceTests
{
    private readonly Mock<IOpenFinanceProvider> _provider = new(MockBehavior.Strict);
    private readonly Mock<IConexaoOpenFinanceRepository> _repository = new(MockBehavior.Strict);
    private readonly Mock<IUsuarioLogado> _usuarioLogado = new();
    private readonly Guid _usuarioId = Guid.NewGuid();

    public OpenFinanceServiceTests()
    {
        _usuarioLogado.Setup(u => u.UsuarioId).Returns(_usuarioId);
    }

    private OpenFinanceService CriarSut() =>
        new(_provider.Object, _repository.Object, _usuarioLogado.Object);

    [Fact]
    public async Task ObterResumoAsync_quando_provider_nao_configurado_retorna_configurado_falso()
    {
        _provider.Setup(p => p.EstaConfigurado).Returns(false);

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.Configurado.Should().BeFalse();
        resumo.SaldoTotalConsolidado.Should().Be(0m);
        resumo.TotalBancosConectados.Should().Be(0);
        resumo.TotalContasBancarias.Should().Be(0);
        resumo.ConectoresDisponiveis.Should().BeEmpty();
        resumo.Conexoes.Should().BeEmpty();
    }

    [Fact]
    public async Task CriarConnectTokenAsync_quando_itemId_pertence_a_outro_usuario_lanca_nao_encontrado()
    {
        _provider.Setup(p => p.EstaConfigurado).Returns(true);
        _repository
            .Setup(r => r.ObterPorItemIdAsync("item-outro", _usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConexaoOpenFinance?)null);

        var acao = () => CriarSut().CriarConnectTokenAsync(new ConnectTokenRequest("item-outro"));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact]
    public async Task RegistrarConexaoAsync_nova_conexao_persiste_e_retorna_saldos_bancarios()
    {
        _provider.Setup(p => p.EstaConfigurado).Returns(true);
        _provider
            .Setup(p => p.ObterItemAsync("item-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PluggyItemSnapshot(
                "item-123",
                200,
                "MeuPluggy",
                "https://cdn.pluggy.ai/assets/connector-icons/200.svg",
                "ef294b",
                "UPDATED",
                "SUCCESS",
                DateTime.UtcNow,
                null));
        _repository
            .Setup(r => r.ObterPorItemIdAsync("item-123", _usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConexaoOpenFinance?)null);
        _repository
            .Setup(r => r.AdicionarAsync(It.IsAny<ConexaoOpenFinance>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _provider
            .Setup(p => p.ListarContasBancariasAsync("item-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ContaBancariaOpenFinanceDto>
            {
                new("acc-1", "Conta Corrente", "Nubank", "CHECKING_ACCOUNT", "1234-5", "0001/1234-5", "BRL", 1500.50m, 1500.50m, 200m, "Sandro"),
                new("acc-2", "Poupança", null, "SAVINGS_ACCOUNT", "9999-0", "0001/9999-0", "BRL", 499.50m, 499.50m, null, "Sandro")
            });

        var resp = await CriarSut().RegistrarConexaoAsync(new RegistrarConexaoOpenFinanceRequest("item-123", "Nubank"));

        resp.ItemId.Should().Be("item-123");
        resp.NomeExibicao.Should().Be("Nubank");
        resp.SaldoTotalEmConta.Should().Be(2000.00m);
        resp.Contas.Should().HaveCount(2);
        _repository.Verify(r => r.AdicionarAsync(
            It.Is<ConexaoOpenFinance>(c => c.UsuarioId == _usuarioId && c.ApelidoInstituicao == "Nubank"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RegistrarConexaoAsync_item_existente_atualiza_em_vez_de_duplicar()
    {
        var existente = new ConexaoOpenFinance
        {
            UsuarioId = _usuarioId,
            ItemId = "item-dup",
            ConnectorId = 200,
            ConectorNome = "MeuPluggy",
            ApelidoInstituicao = "Itaú",
            Status = "UPDATING"
        };

        _provider.Setup(p => p.EstaConfigurado).Returns(true);
        _provider
            .Setup(p => p.ObterItemAsync("item-dup", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PluggyItemSnapshot("item-dup", 200, "MeuPluggy", null, null, "UPDATED", "SUCCESS", DateTime.UtcNow, null));
        _repository
            .Setup(r => r.ObterPorItemIdAsync("item-dup", _usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existente);
        _repository
            .Setup(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _provider
            .Setup(p => p.ListarContasBancariasAsync("item-dup", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ContaBancariaOpenFinanceDto>());

        var resp = await CriarSut().RegistrarConexaoAsync(new RegistrarConexaoOpenFinanceRequest("item-dup"));

        resp.Status.Should().Be("UPDATED");
        resp.NomeExibicao.Should().Be("Itaú");
        _repository.Verify(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ObterResumoAsync_isola_erro_de_um_banco_e_consolida_saldos_dos_demais()
    {
        var c1 = new ConexaoOpenFinance { UsuarioId = _usuarioId, ItemId = "item-ok", ConnectorId = 200, ConectorNome = "MeuPluggy", ApelidoInstituicao = "Banco OK", Status = "UPDATED" };
        var c2 = new ConexaoOpenFinance { UsuarioId = _usuarioId, ItemId = "item-erro", ConnectorId = 200, ConectorNome = "MeuPluggy", ApelidoInstituicao = "Banco Erro", Status = "UPDATED" };

        _provider.Setup(p => p.EstaConfigurado).Returns(true);
        _provider.Setup(p => p.ListarConectoresDisponiveisAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ConectorOpenFinanceDto>
            {
                new(200, "MeuPluggy", "PERSONAL_BANK", true, true, null, "ef294b", "https://meu.pluggy.ai/", "ONLINE", ["ACCOUNTS"])
            });
        _repository.Setup(r => r.ListarPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ConexaoOpenFinance> { c1, c2 });

        _provider.Setup(p => p.ObterItemAsync("item-ok", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PluggyItemSnapshot("item-ok", 200, "MeuPluggy", null, null, "UPDATED", null, null, null));
        _provider.Setup(p => p.ListarContasBancariasAsync("item-ok", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ContaBancariaOpenFinanceDto>
            {
                new("a1", "CC", null, "CHECKING_ACCOUNT", "1", "0001/1", "BRL", 3200.00m, null, null, null),
                new("a2", "USD", null, "CHECKING_ACCOUNT", "2", "0001/2", "USD", 500.00m, null, null, null)
            });

        _provider.Setup(p => p.ObterItemAsync("item-erro", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RegraDeNegocioException("Timeout na Pluggy"));

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.Configurado.Should().BeTrue();
        resumo.TotalBancosConectados.Should().Be(2);
        resumo.TotalContasBancarias.Should().Be(2);
        resumo.SaldoTotalConsolidado.Should().Be(3200.00m);
        resumo.Conexoes[0].ErroConsultaContas.Should().BeNull();
        resumo.Conexoes[1].ErroConsultaContas.Should().Contain("Timeout na Pluggy");
    }

    [Fact]
    public async Task RemoverConexaoAsync_quando_revogarNaPluggy_true_remove_na_pluggy_e_local()
    {
        var conexao = new ConexaoOpenFinance { UsuarioId = _usuarioId, ItemId = "item-del", ConectorNome = "MeuPluggy", Status = "UPDATED" };

        _repository.Setup(r => r.ObterPorIdAsync(conexao.Id, _usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync(conexao);
        _provider.Setup(p => p.EstaConfigurado).Returns(true);
        _provider.Setup(p => p.RemoverItemAsync("item-del", It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _repository.Setup(r => r.RemoverAsync(conexao, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        await CriarSut().RemoverConexaoAsync(conexao.Id, revogarNaPluggy: true);

        _provider.Verify(p => p.RemoverItemAsync("item-del", It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(r => r.RemoverAsync(conexao, It.IsAny<CancellationToken>()), Times.Once);
    }
}
