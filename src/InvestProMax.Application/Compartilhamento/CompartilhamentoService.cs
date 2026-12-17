using InvestProMax.Application.Common.Exceptions;
using InvestProMax.Application.Common.Interfaces;
using InvestProMax.Domain.Entidades;
using InvestProMax.Domain.Enums;

namespace InvestProMax.Application.Compartilhamento;

public interface ICompartilhamentoService
{
    Task<ResumoCompartilhamentosResponse> ObterResumoAsync(CancellationToken ct = default);
    Task<CompartilhamentoConcedidoDto> CriarAsync(CriarCompartilhamentoRequest request, CancellationToken ct = default);
    Task<CompartilhamentoConcedidoDto> AtualizarAsync(Guid id, AtualizarCompartilhamentoRequest request, CancellationToken ct = default);
    Task RemoverAsync(Guid id, CancellationToken ct = default);
}

public sealed class CompartilhamentoService : ICompartilhamentoService
{
    private readonly ICompartilhamentoCarteiraRepository _repository;
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IUsuarioLogado _usuarioLogado;

    public CompartilhamentoService(
        ICompartilhamentoCarteiraRepository repository,
        IUsuarioRepository usuarioRepository,
        IUsuarioLogado usuarioLogado)
    {
        _repository = repository;
        _usuarioRepository = usuarioRepository;
        _usuarioLogado = usuarioLogado;
    }

    public async Task<ResumoCompartilhamentosResponse> ObterResumoAsync(CancellationToken ct = default)
    {
        var usuarioId = _usuarioLogado.UsuarioAutenticadoId;

        var concedidos = await _repository.ListarConcedidosAsync(usuarioId, ct);
        var recebidos = await _repository.ListarRecebidosAsync(usuarioId, ct);

        return new ResumoCompartilhamentosResponse(
            Concedidos: concedidos.Select(MapearConcedido).ToList(),
            Recebidos: recebidos.Select(MapearRecebido).ToList());
    }

    public async Task<CompartilhamentoConcedidoDto> CriarAsync(
        CriarCompartilhamentoRequest request,
        CancellationToken ct = default)
    {
        ValidarPeloMenosUmModulo(request.PermiteInvestimentos, request.PermiteContasAPagar, request.PermiteOpenFinance);

        var titularId = _usuarioLogado.UsuarioAutenticadoId;
        var identificador = request.IdentificadorUsuario.Trim();

        var convidado = await _usuarioRepository.ObterPorNomeUsuarioAsync(identificador, ct);
        if (convidado is null || !convidado.Ativo || convidado.StatusCadastro != StatusCadastroUsuario.Aprovado)
        {
            throw new NaoEncontradoException(
                "Usuário não encontrado ou ainda não aprovado no InvestProMax. Peça para a pessoa criar e ativar a conta primeiro.");
        }

        if (convidado.Id == titularId)
        {
            throw new RegraDeNegocioException("Você não pode compartilhar sua carteira consigo mesmo.");
        }

        var jaExiste = await _repository.ObterPorParAsync(titularId, convidado.Id, ct);
        if (jaExiste is not null)
        {
            throw new RegraDeNegocioException(
                "Você já compartilha dados com este usuário. Edite as permissões existentes na lista abaixo.");
        }

        var agora = DateTime.UtcNow;
        var entidade = new CompartilhamentoCarteira
        {
            TitularUsuarioId = titularId,
            ConvidadoUsuarioId = convidado.Id,
            NivelPermissao = request.NivelPermissao,
            PermiteInvestimentos = request.PermiteInvestimentos,
            PermiteContasAPagar = request.PermiteContasAPagar,
            PermiteOpenFinance = request.PermiteOpenFinance,
            CriadoEmUtc = agora,
            AtualizadoEmUtc = agora,
            Convidado = convidado
        };

        await _repository.AdicionarAsync(entidade, ct);
        return MapearConcedido(entidade);
    }

    public async Task<CompartilhamentoConcedidoDto> AtualizarAsync(
        Guid id,
        AtualizarCompartilhamentoRequest request,
        CancellationToken ct = default)
    {
        ValidarPeloMenosUmModulo(request.PermiteInvestimentos, request.PermiteContasAPagar, request.PermiteOpenFinance);

        var usuarioId = _usuarioLogado.UsuarioAutenticadoId;
        var entidade = await _repository.ObterPorIdAsync(id, ct);
        if (entidade is null || entidade.TitularUsuarioId != usuarioId)
        {
            throw new NaoEncontradoException("Compartilhamento não encontrado.");
        }

        entidade.NivelPermissao = request.NivelPermissao;
        entidade.PermiteInvestimentos = request.PermiteInvestimentos;
        entidade.PermiteContasAPagar = request.PermiteContasAPagar;
        entidade.PermiteOpenFinance = request.PermiteOpenFinance;
        entidade.AtualizadoEmUtc = DateTime.UtcNow;

        await _repository.AtualizarAsync(entidade, ct);
        return MapearConcedido(entidade);
    }

    public async Task RemoverAsync(Guid id, CancellationToken ct = default)
    {
        var usuarioId = _usuarioLogado.UsuarioAutenticadoId;
        var entidade = await _repository.ObterPorIdAsync(id, ct);
        if (entidade is null || (entidade.TitularUsuarioId != usuarioId && entidade.ConvidadoUsuarioId != usuarioId))
        {
            throw new NaoEncontradoException("Compartilhamento não encontrado.");
        }

        await _repository.RemoverAsync(entidade, ct);
    }

    private static void ValidarPeloMenosUmModulo(bool investimentos, bool contasAPagar, bool openFinance)
    {
        if (!investimentos && !contasAPagar && !openFinance)
        {
            throw new RegraDeNegocioException(
                "Selecione pelo menos um módulo para compartilhar (Investimentos, Contas a pagar ou Open Finance).");
        }
    }

    private static CompartilhamentoConcedidoDto MapearConcedido(CompartilhamentoCarteira c) =>
        new(
            Id: c.Id,
            ConvidadoUsuarioId: c.ConvidadoUsuarioId,
            ConvidadoNome: c.Convidado?.Nome ?? string.Empty,
            ConvidadoNomeUsuario: c.Convidado?.NomeUsuario ?? string.Empty,
            ConvidadoEmail: c.Convidado?.Email ?? string.Empty,
            NivelPermissao: c.NivelPermissao,
            PermiteInvestimentos: c.PermiteInvestimentos,
            PermiteContasAPagar: c.PermiteContasAPagar,
            PermiteOpenFinance: c.PermiteOpenFinance,
            CriadoEmUtc: c.CriadoEmUtc,
            AtualizadoEmUtc: c.AtualizadoEmUtc);

    private static CompartilhamentoRecebidoDto MapearRecebido(CompartilhamentoCarteira c) =>
        new(
            Id: c.Id,
            TitularUsuarioId: c.TitularUsuarioId,
            TitularNome: c.Titular?.Nome ?? string.Empty,
            TitularNomeUsuario: c.Titular?.NomeUsuario ?? string.Empty,
            TitularEmail: c.Titular?.Email ?? string.Empty,
            NivelPermissao: c.NivelPermissao,
            PermiteInvestimentos: c.PermiteInvestimentos,
            PermiteContasAPagar: c.PermiteContasAPagar,
            PermiteOpenFinance: c.PermiteOpenFinance,
            CriadoEmUtc: c.CriadoEmUtc,
            AtualizadoEmUtc: c.AtualizadoEmUtc);
}
