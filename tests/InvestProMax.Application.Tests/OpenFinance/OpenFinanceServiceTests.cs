using System.Security.Cryptography;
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
    private readonly Mock<ICredencialPluggyRepository> _credencialRepository = new(MockBehavior.Strict);
    private readonly Mock<ICriptografiaSegredos> _criptografia = new(MockBehavior.Strict);
    private readonly Mock<IUsuarioLogado> _usuarioLogado = new();
    private readonly Guid _usuarioId = Guid.NewGuid();

    public OpenFinanceServiceTests()
    {
        _usuarioLogado.Setup(u => u.UsuarioId).Returns(_usuarioId);
    }

    private OpenFinanceService CriarSut() =>
        new(_provider.Object, _repository.Object, _credencialRepository.Object, _criptografia.Object, _usuarioLogado.Object);

    private CredencialPluggy ConfigurarCredencialUsuario(string clientId = "cid-1", string secretPlano = "pluggy_sk_segredo_1234", string secretCifrado = "v1:cifrado")
    {
        var cred = new CredencialPluggy
        {
            UsuarioId = _usuarioId,
            ClientId = clientId,
            ClientSecretCriptografado = secretCifrado,
            AtualizadoEmUtc = DateTime.UtcNow
        };
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _credencialRepository.Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync(cred);
        _criptografia.Setup(c => c.Descriptografar(secretCifrado)).Returns(secretPlano);
        return cred;
    }

    [Fact]
    public async Task ObterResumoAsync_quando_servidor_sem_chave_retorna_servidor_configurado_falso()
    {
        _criptografia.Setup(c => c.EstaConfigurada).Returns(false);

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.ServidorConfigurado.Should().BeFalse();
        resumo.Configurado.Should().BeFalse();
        resumo.Credencial.Should().BeNull();
        resumo.ConectoresDisponiveis.Should().BeEmpty();
        resumo.Conexoes.Should().BeEmpty();
    }

    [Fact]
    public async Task ObterResumoAsync_quando_usuario_sem_credencial_retorna_configurado_falso_sem_chamar_provider()
    {
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _credencialRepository
            .Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((CredencialPluggy?)null);

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.ServidorConfigurado.Should().BeTrue();
        resumo.Configurado.Should().BeFalse();
        resumo.Credencial.Should().NotBeNull();
        resumo.Credencial!.Cadastrada.Should().BeFalse();
        resumo.ConectoresDisponiveis.Should().BeEmpty();
        resumo.Conexoes.Should().BeEmpty();
        _provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SalvarCredencialAsync_valido_valida_criptografa_e_adiciona()
    {
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _provider
            .Setup(p => p.ValidarCredenciaisAsync(
                It.Is<PluggyCredenciais>(c => c.ClientId == "cid-novo" && c.ClientSecret == "pluggy_sk_abc123456789"),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _credencialRepository
            .Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((CredencialPluggy?)null);
        _criptografia.Setup(c => c.Criptografar("pluggy_sk_abc123456789")).Returns("v1:cipher");
        _credencialRepository
            .Setup(r => r.AdicionarAsync(
                It.Is<CredencialPluggy>(c => c.UsuarioId == _usuarioId && c.ClientId == "cid-novo" && c.ClientSecretCriptografado == "v1:cipher"),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _provider
            .Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var resp = await CriarSut().SalvarCredencialAsync(new SalvarCredencialPluggyRequest(" cid-novo ", " pluggy_sk_abc123456789 "));

        resp.Cadastrada.Should().BeTrue();
        resp.ClientId.Should().Be("cid-novo");
        resp.ClientSecretMascarado.Should().Be("pluggy_sk_••••••••6789");
        _credencialRepository.Verify(r => r.AdicionarAsync(It.IsAny<CredencialPluggy>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SalvarCredencialAsync_invalido_nao_persiste()
    {
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _provider
            .Setup(p => p.ValidarCredenciaisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RegraDeNegocioException("Client ID ou Client Secret inválidos na Pluggy."));

        var acao = () => CriarSut().SalvarCredencialAsync(new SalvarCredencialPluggyRequest("cid", "secret-ruim"));

        await acao.Should().ThrowAsync<RegraDeNegocioException>();
        _credencialRepository.VerifyNoOtherCalls();
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SalvarCredencialAsync_trocando_clientId_zera_conexoes_locais()
    {
        var existente = new CredencialPluggy
        {
            UsuarioId = _usuarioId,
            ClientId = "cid-antigo",
            ClientSecretCriptografado = "v1:old"
        };
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _provider.Setup(p => p.ValidarCredenciaisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _credencialRepository.Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync(existente);
        _criptografia.Setup(c => c.Criptografar("pluggy_sk_novo_9999")).Returns("v1:new");
        _repository.Setup(r => r.ZerarDoUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _credencialRepository.Setup(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _provider
            .Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var resp = await CriarSut().SalvarCredencialAsync(new SalvarCredencialPluggyRequest("cid-novo", "pluggy_sk_novo_9999"));

        resp.ClientId.Should().Be("cid-novo");
        _repository.Verify(r => r.ZerarDoUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()), Times.Once);
        _credencialRepository.Verify(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SalvarCredencialAsync_mesmo_clientId_nao_zera_conexoes_locais()
    {
        var existente = new CredencialPluggy
        {
            UsuarioId = _usuarioId,
            ClientId = "cid-igual",
            ClientSecretCriptografado = "v1:old"
        };
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _provider.Setup(p => p.ValidarCredenciaisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _credencialRepository.Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync(existente);
        _criptografia.Setup(c => c.Criptografar("pluggy_sk_rotacionado_8888")).Returns("v1:rotated");
        _credencialRepository.Setup(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _provider
            .Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await CriarSut().SalvarCredencialAsync(new SalvarCredencialPluggyRequest("cid-igual", "pluggy_sk_rotacionado_8888"));

        _repository.Verify(r => r.ZerarDoUsuarioAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _credencialRepository.Verify(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RemoverCredencialAsync_zera_conexoes_e_remove_credencial()
    {
        var existente = new CredencialPluggy { UsuarioId = _usuarioId, ClientId = "cid", ClientSecretCriptografado = "v1:x" };
        _credencialRepository.Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync(existente);
        _repository.Setup(r => r.ZerarDoUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _credencialRepository.Setup(r => r.RemoverAsync(existente, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        await CriarSut().RemoverCredencialAsync();

        _repository.Verify(r => r.ZerarDoUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()), Times.Once);
        _credencialRepository.Verify(r => r.RemoverAsync(existente, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CriarConnectTokenAsync_sem_credencial_lanca_regra_de_negocio()
    {
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _credencialRepository.Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync((CredencialPluggy?)null);

        var acao = () => CriarSut().CriarConnectTokenAsync(new ConnectTokenRequest());

        await acao.Should().ThrowAsync<RegraDeNegocioException>();
    }

    [Fact]
    public async Task ObterResumoAsync_quando_descriptografia_falha_lanca_regra_de_negocio()
    {
        var existente = new CredencialPluggy { UsuarioId = _usuarioId, ClientId = "cid", ClientSecretCriptografado = "v1:corrompido" };
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _credencialRepository.Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync(existente);
        _criptografia.Setup(c => c.Descriptografar("v1:corrompido")).Throws(new CryptographicException("Tag mismatch"));

        var acao = () => CriarSut().ObterResumoAsync();

        await acao.Should().ThrowAsync<RegraDeNegocioException>()
            .WithMessage("*chave de criptografia*");
    }

    [Fact]
    public async Task CriarConnectTokenAsync_quando_itemId_pertence_a_outro_usuario_lanca_nao_encontrado()
    {
        ConfigurarCredencialUsuario();
        _repository
            .Setup(r => r.ObterPorItemIdAsync("item-outro", _usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConexaoOpenFinance?)null);

        var acao = () => CriarSut().CriarConnectTokenAsync(new ConnectTokenRequest("item-outro"));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact]
    public async Task RegistrarConexaoAsync_nova_conexao_persiste_e_retorna_saldos_bancarios()
    {
        ConfigurarCredencialUsuario("cid-1", "pluggy_sk_segredo_1234");
        _provider
            .Setup(p => p.ObterItemAsync(
                It.Is<PluggyCredenciais>(c => c.ClientId == "cid-1"),
                "item-123",
                It.IsAny<CancellationToken>()))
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
            .Setup(p => p.ListarContasBancariasAsync(
                It.Is<PluggyCredenciais>(c => c.ClientId == "cid-1"),
                "item-123",
                It.IsAny<CancellationToken>()))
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
        ConfigurarCredencialUsuario();
        var existente = new ConexaoOpenFinance
        {
            UsuarioId = _usuarioId,
            ItemId = "item-dup",
            ConnectorId = 200,
            ConectorNome = "MeuPluggy",
            ApelidoInstituicao = "Itaú",
            Status = "UPDATING"
        };

        _provider
            .Setup(p => p.ObterItemAsync(It.IsAny<PluggyCredenciais>(), "item-dup", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PluggyItemSnapshot("item-dup", 200, "MeuPluggy", null, null, "UPDATED", "SUCCESS", DateTime.UtcNow, null));
        _repository
            .Setup(r => r.ObterPorItemIdAsync("item-dup", _usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existente);
        _repository
            .Setup(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _provider
            .Setup(p => p.ListarContasBancariasAsync(It.IsAny<PluggyCredenciais>(), "item-dup", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ContaBancariaOpenFinanceDto>());

        var resp = await CriarSut().RegistrarConexaoAsync(new RegistrarConexaoOpenFinanceRequest("item-dup"));

        resp.Status.Should().Be("UPDATED");
        resp.NomeExibicao.Should().Be("Itaú");
        _repository.Verify(r => r.AtualizarAsync(existente, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ObterResumoAsync_isola_erro_de_um_banco_e_consolida_saldos_dos_demais()
    {
        ConfigurarCredencialUsuario();
        var c1 = new ConexaoOpenFinance { UsuarioId = _usuarioId, ItemId = "item-ok", ConnectorId = 200, ConectorNome = "MeuPluggy", ApelidoInstituicao = "Banco OK", Status = "UPDATED" };
        var c2 = new ConexaoOpenFinance { UsuarioId = _usuarioId, ItemId = "item-erro", ConnectorId = 200, ConectorNome = "MeuPluggy", ApelidoInstituicao = "Banco Erro", Status = "UPDATED" };

        _provider.Setup(p => p.ListarConectoresDisponiveisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ConectorOpenFinanceDto>
            {
                new(200, "MeuPluggy", "PERSONAL_BANK", true, true, null, "ef294b", "https://meu.pluggy.ai/", "ONLINE", ["ACCOUNTS"])
            });
        _provider.Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repository.Setup(r => r.ListarPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ConexaoOpenFinance> { c1, c2 });

        _provider.Setup(p => p.ObterItemAsync(It.IsAny<PluggyCredenciais>(), "item-ok", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PluggyItemSnapshot("item-ok", 200, "MeuPluggy", null, null, "UPDATED", null, null, null));
        _provider.Setup(p => p.ListarContasBancariasAsync(It.IsAny<PluggyCredenciais>(), "item-ok", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ContaBancariaOpenFinanceDto>
            {
                new("a1", "CC", null, "CHECKING_ACCOUNT", "1", "0001/1", "BRL", 3200.00m, null, null, null),
                new("a2", "USD", null, "CHECKING_ACCOUNT", "2", "0001/2", "USD", 500.00m, null, null, null)
            });

        _provider.Setup(p => p.ObterItemAsync(It.IsAny<PluggyCredenciais>(), "item-erro", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RegraDeNegocioException("Timeout na Pluggy"));

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.ServidorConfigurado.Should().BeTrue();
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
        ConfigurarCredencialUsuario();
        var conexao = new ConexaoOpenFinance { UsuarioId = _usuarioId, ItemId = "item-del", ConectorNome = "MeuPluggy", Status = "UPDATED" };

        _repository.Setup(r => r.ObterPorIdAsync(conexao.Id, _usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync(conexao);
        _provider.Setup(p => p.RemoverItemAsync(It.IsAny<PluggyCredenciais>(), "item-del", It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _repository.Setup(r => r.RemoverAsync(conexao, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        await CriarSut().RemoverConexaoAsync(conexao.Id, revogarNaPluggy: true);

        _provider.Verify(p => p.RemoverItemAsync(It.IsAny<PluggyCredenciais>(), "item-del", It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(r => r.RemoverAsync(conexao, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ObterResumoAsync_importa_novos_bancos_via_ListarItensAsync_sem_rechamar_ObterItemAsync()
    {
        ConfigurarCredencialUsuario();
        var armazenadas = new List<ConexaoOpenFinance>();
        var snapshot = new PluggyItemSnapshot("item-inter", 200, "Inter", null, "FF7A00", "UPDATED", "SUCCESS", DateTime.UtcNow, null);

        _provider.Setup(p => p.ListarConectoresDisponiveisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _provider.Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([snapshot]);
        _repository.Setup(r => r.ListarPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => armazenadas);
        _repository.Setup(r => r.AdicionarAsync(It.IsAny<ConexaoOpenFinance>(), It.IsAny<CancellationToken>()))
            .Callback<ConexaoOpenFinance, CancellationToken>((c, _) => armazenadas.Add(c))
            .Returns(Task.CompletedTask);
        _provider.Setup(p => p.ListarContasBancariasAsync(It.IsAny<PluggyCredenciais>(), "item-inter", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new("acc-inter", "Conta Inter", null, "CHECKING_ACCOUNT", "78-8", "0001/78-8", "BRL", 85.08m, 85.08m, null, null)]);

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.TotalBancosConectados.Should().Be(1);
        resumo.SaldoTotalConsolidado.Should().Be(85.08m);
        _provider.Verify(p => p.ObterItemAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _repository.Verify(r => r.AdicionarAsync(It.Is<ConexaoOpenFinance>(c => c.ItemId == "item-inter" && c.UsuarioId == _usuarioId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ObterResumoAsync_quando_ListarItensAsync_falha_mantem_conexoes_locais()
    {
        ConfigurarCredencialUsuario();
        var local = new ConexaoOpenFinance { UsuarioId = _usuarioId, ItemId = "item-local", ConnectorId = 200, ConectorNome = "MeuPluggy", Status = "UPDATED" };

        _provider.Setup(p => p.ListarConectoresDisponiveisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _provider.Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RegraDeNegocioException("Erro temporário v2/items"));
        _repository.Setup(r => r.ListarPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([local]);
        _provider.Setup(p => p.ObterItemAsync(It.IsAny<PluggyCredenciais>(), "item-local", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PluggyItemSnapshot("item-local", 200, "MeuPluggy", null, null, "UPDATED", null, null, null));
        _provider.Setup(p => p.ListarContasBancariasAsync(It.IsAny<PluggyCredenciais>(), "item-local", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new("a1", "CC", null, "CHECKING_ACCOUNT", "1", "1", "BRL", 100m, null, null, null)]);

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.TotalBancosConectados.Should().Be(1);
        resumo.SaldoTotalConsolidado.Should().Be(100m);
    }

    [Fact]
    public async Task SalvarCredencialAsync_dispara_sincronizacao_inicial_via_ListarItensAsync()
    {
        _criptografia.Setup(c => c.EstaConfigurada).Returns(true);
        _provider.Setup(p => p.ValidarCredenciaisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _credencialRepository.Setup(r => r.ObterPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync((CredencialPluggy?)null);
        _criptografia.Setup(c => c.Criptografar("pluggy_sk_12345678")).Returns("v1:cipher");
        _credencialRepository.Setup(r => r.AdicionarAsync(It.IsAny<CredencialPluggy>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _provider.Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new("item-auto", 200, "Nubank", null, null, "UPDATED", "SUCCESS", DateTime.UtcNow, null)]);
        _repository.Setup(r => r.ListarPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _repository.Setup(r => r.AdicionarAsync(It.IsAny<ConexaoOpenFinance>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        await CriarSut().SalvarCredencialAsync(new SalvarCredencialPluggyRequest("cid", "pluggy_sk_12345678"));

        _repository.Verify(r => r.AdicionarAsync(It.Is<ConexaoOpenFinance>(c => c.ItemId == "item-auto" && c.UsuarioId == _usuarioId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RegistrarConexaoAsync_e_ObterResumoAsync_quando_MeuPluggy_sem_apelido_usa_nome_da_conta_bancaria()
    {
        ConfigurarCredencialUsuario();
        var conexaoSemApelido = new ConexaoOpenFinance
        {
            UsuarioId = _usuarioId,
            ItemId = "item-inter",
            ConnectorId = 200,
            ConectorNome = "MeuPluggy",
            ApelidoInstituicao = null,
            Status = "UPDATED"
        };

        _provider
            .Setup(p => p.ObterItemAsync(It.IsAny<PluggyCredenciais>(), "item-inter", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PluggyItemSnapshot("item-inter", 200, "MeuPluggy", null, null, "UPDATED", "SUCCESS", DateTime.UtcNow, null));
        _repository
            .Setup(r => r.ObterPorItemIdAsync("item-inter", _usuarioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConexaoOpenFinance?)null);
        _repository
            .Setup(r => r.AdicionarAsync(It.IsAny<ConexaoOpenFinance>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _provider
            .Setup(p => p.ListarContasBancariasAsync(It.IsAny<PluggyCredenciais>(), "item-inter", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new("acc-1", " BANCO INTER ", null, "CHECKING_ACCOUNT", "06005978-8", "077/0001/06005978-8", "BRL", 85.08m, 85.08m, 85.08m, "Sandro")]);

        var registro = await CriarSut().RegistrarConexaoAsync(new RegistrarConexaoOpenFinanceRequest("item-inter"));
        registro.NomeExibicao.Should().Be("BANCO INTER");

        _provider.Setup(p => p.ListarConectoresDisponiveisAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _provider.Setup(p => p.ListarItensAsync(It.IsAny<PluggyCredenciais>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _repository.Setup(r => r.ListarPorUsuarioAsync(_usuarioId, It.IsAny<CancellationToken>())).ReturnsAsync([conexaoSemApelido]);
        _repository.Setup(r => r.AtualizarAsync(conexaoSemApelido, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var resumo = await CriarSut().ObterResumoAsync();
        resumo.Conexoes.Should().ContainSingle();
        resumo.Conexoes[0].ErroConsultaContas.Should().BeNull();
        resumo.Conexoes[0].NomeExibicao.Should().Be("BANCO INTER");

        conexaoSemApelido.ApelidoInstituicao = "Inter PJ";
        var resumoComApelido = await CriarSut().ObterResumoAsync();
        resumoComApelido.Conexoes[0].ErroConsultaContas.Should().BeNull();
        resumoComApelido.Conexoes[0].NomeExibicao.Should().Be("Inter PJ");
    }
}
