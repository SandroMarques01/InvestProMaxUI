using FluentAssertions;
using InvestProMax.Application.Common.Exceptions;
using InvestProMax.Application.Common.Interfaces;
using InvestProMax.Application.Compartilhamento;
using InvestProMax.Domain.Entidades;
using InvestProMax.Domain.Enums;
using Moq;
using Xunit;

namespace InvestProMax.Application.Tests.Compartilhamento;

public class CompartilhamentoServiceTests
{
    private readonly Mock<ICompartilhamentoCarteiraRepository> _repository = new(MockBehavior.Strict);
    private readonly Mock<IUsuarioRepository> _usuarioRepository = new(MockBehavior.Strict);
    private readonly Mock<IUsuarioLogado> _usuarioLogado = new();
    private readonly Guid _titularId = Guid.NewGuid();
    private readonly Guid _convidadoId = Guid.NewGuid();

    public CompartilhamentoServiceTests()
    {
        _usuarioLogado.Setup(u => u.UsuarioId).Returns(_titularId);
        _usuarioLogado.Setup(u => u.UsuarioAutenticadoId).Returns(_titularId);
    }

    private CompartilhamentoService CriarSut() =>
        new(_repository.Object, _usuarioRepository.Object, _usuarioLogado.Object);

    private Usuario CriarUsuario(Guid id, string login = "esposa", bool ativo = true, StatusCadastroUsuario status = StatusCadastroUsuario.Aprovado) =>
        new()
        {
            Id = id,
            Nome = "Maria Silva",
            NomeUsuario = login,
            Email = $"{login}@exemplo.com",
            Ativo = ativo,
            StatusCadastro = status
        };

    [Fact]
    public async Task CriarAsync_valido_persiste_e_retorna_compartilhamento()
    {
        var convidado = CriarUsuario(_convidadoId);
        _usuarioRepository.Setup(r => r.ObterPorNomeUsuarioAsync("esposa@exemplo.com", It.IsAny<CancellationToken>())).ReturnsAsync(convidado);
        _repository.Setup(r => r.ObterPorParAsync(_titularId, _convidadoId, It.IsAny<CancellationToken>())).ReturnsAsync((CompartilhamentoCarteira?)null);
        _repository.Setup(r => r.AdicionarAsync(It.IsAny<CompartilhamentoCarteira>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var resp = await CriarSut().CriarAsync(new CriarCompartilhamentoRequest(
            " esposa@exemplo.com ",
            NivelPermissaoCompartilhamento.SomenteLeitura,
            PermiteInvestimentos: true,
            PermiteContasAPagar: false,
            PermiteOpenFinance: true));

        resp.ConvidadoUsuarioId.Should().Be(_convidadoId);
        resp.ConvidadoNome.Should().Be("Maria Silva");
        resp.NivelPermissao.Should().Be(NivelPermissaoCompartilhamento.SomenteLeitura);
        resp.PermiteInvestimentos.Should().BeTrue();
        resp.PermiteContasAPagar.Should().BeFalse();
        resp.PermiteOpenFinance.Should().BeTrue();
        _repository.Verify(r => r.AdicionarAsync(
            It.Is<CompartilhamentoCarteira>(c => c.TitularUsuarioId == _titularId && c.ConvidadoUsuarioId == _convidadoId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CriarAsync_sem_modulos_lanca_regra_de_negocio()
    {
        var acao = () => CriarSut().CriarAsync(new CriarCompartilhamentoRequest(
            "esposa",
            NivelPermissaoCompartilhamento.SomenteLeitura,
            false,
            false,
            false));

        await acao.Should().ThrowAsync<RegraDeNegocioException>();
        _usuarioRepository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, StatusCadastroUsuario.Aprovado)]
    [InlineData(true, StatusCadastroUsuario.PendenteAprovacaoAdmin)]
    [InlineData(true, StatusCadastroUsuario.PendenteTelegram)]
    [InlineData(true, StatusCadastroUsuario.Rejeitado)]
    public async Task CriarAsync_usuario_inativo_ou_nao_aprovado_lanca_nao_encontrado(bool ativo, StatusCadastroUsuario status)
    {
        var convidado = CriarUsuario(_convidadoId, ativo: ativo, status: status);
        _usuarioRepository.Setup(r => r.ObterPorNomeUsuarioAsync("esposa", It.IsAny<CancellationToken>())).ReturnsAsync(convidado);

        var acao = () => CriarSut().CriarAsync(new CriarCompartilhamentoRequest(
            "esposa", NivelPermissaoCompartilhamento.SomenteLeitura, true, false, false));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact]
    public async Task CriarAsync_consigo_mesmo_lanca_regra_de_negocio()
    {
        var proprio = CriarUsuario(_titularId, login: "sandro");
        _usuarioRepository.Setup(r => r.ObterPorNomeUsuarioAsync("sandro", It.IsAny<CancellationToken>())).ReturnsAsync(proprio);

        var acao = () => CriarSut().CriarAsync(new CriarCompartilhamentoRequest(
            "sandro", NivelPermissaoCompartilhamento.SomenteLeitura, true, false, false));

        await acao.Should().ThrowAsync<RegraDeNegocioException>()
            .WithMessage("*consigo mesmo*");
    }

    [Fact]
    public async Task CriarAsync_duplicado_lanca_regra_de_negocio()
    {
        var convidado = CriarUsuario(_convidadoId);
        _usuarioRepository.Setup(r => r.ObterPorNomeUsuarioAsync("esposa", It.IsAny<CancellationToken>())).ReturnsAsync(convidado);
        _repository.Setup(r => r.ObterPorParAsync(_titularId, _convidadoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompartilhamentoCarteira { TitularUsuarioId = _titularId, ConvidadoUsuarioId = _convidadoId });

        var acao = () => CriarSut().CriarAsync(new CriarCompartilhamentoRequest(
            "esposa", NivelPermissaoCompartilhamento.SomenteLeitura, true, false, false));

        await acao.Should().ThrowAsync<RegraDeNegocioException>()
            .WithMessage("*já compartilha*");
    }

    [Fact]
    public async Task AtualizarAsync_quando_nao_eh_titular_lanca_nao_encontrado()
    {
        var outroTitularId = Guid.NewGuid();
        var entidade = new CompartilhamentoCarteira { TitularUsuarioId = outroTitularId, ConvidadoUsuarioId = _titularId };
        _repository.Setup(r => r.ObterPorIdAsync(entidade.Id, It.IsAny<CancellationToken>())).ReturnsAsync(entidade);

        var acao = () => CriarSut().AtualizarAsync(
            entidade.Id,
            new AtualizarCompartilhamentoRequest(NivelPermissaoCompartilhamento.LeituraEEscrita, true, true, false));

        await acao.Should().ThrowAsync<NaoEncontradoException>();
    }

    [Fact]
    public async Task RemoverAsync_permite_titular_revogar_ou_convidado_sair()
    {
        var c1 = new CompartilhamentoCarteira { TitularUsuarioId = _titularId, ConvidadoUsuarioId = _convidadoId };
        var c2 = new CompartilhamentoCarteira { TitularUsuarioId = _convidadoId, ConvidadoUsuarioId = _titularId };

        _repository.Setup(r => r.ObterPorIdAsync(c1.Id, It.IsAny<CancellationToken>())).ReturnsAsync(c1);
        _repository.Setup(r => r.RemoverAsync(c1, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        await CriarSut().RemoverAsync(c1.Id);

        _repository.Setup(r => r.ObterPorIdAsync(c2.Id, It.IsAny<CancellationToken>())).ReturnsAsync(c2);
        _repository.Setup(r => r.RemoverAsync(c2, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        await CriarSut().RemoverAsync(c2.Id);

        _repository.Verify(r => r.RemoverAsync(c1, It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(r => r.RemoverAsync(c2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ObterResumoAsync_usa_UsuarioAutenticadoId_mesmo_em_carteira_compartilhada()
    {
        var outroUsuarioId = Guid.NewGuid();
        _usuarioLogado.Setup(u => u.UsuarioId).Returns(outroUsuarioId);
        _usuarioLogado.Setup(u => u.UsuarioAutenticadoId).Returns(_titularId);

        _repository.Setup(r => r.ListarConcedidosAsync(_titularId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _repository.Setup(r => r.ListarRecebidosAsync(_titularId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var resumo = await CriarSut().ObterResumoAsync();

        resumo.Concedidos.Should().BeEmpty();
        resumo.Recebidos.Should().BeEmpty();
        _repository.Verify(r => r.ListarConcedidosAsync(_titularId, It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(r => r.ListarRecebidosAsync(_titularId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
