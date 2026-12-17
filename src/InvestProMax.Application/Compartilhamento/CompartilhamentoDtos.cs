using InvestProMax.Domain.Enums;

namespace InvestProMax.Application.Compartilhamento;

public sealed record CompartilhamentoConcedidoDto(
    Guid Id,
    Guid ConvidadoUsuarioId,
    string ConvidadoNome,
    string ConvidadoNomeUsuario,
    string ConvidadoEmail,
    NivelPermissaoCompartilhamento NivelPermissao,
    bool PermiteInvestimentos,
    bool PermiteContasAPagar,
    bool PermiteOpenFinance,
    DateTime CriadoEmUtc,
    DateTime AtualizadoEmUtc);

public sealed record CompartilhamentoRecebidoDto(
    Guid Id,
    Guid TitularUsuarioId,
    string TitularNome,
    string TitularNomeUsuario,
    string TitularEmail,
    NivelPermissaoCompartilhamento NivelPermissao,
    bool PermiteInvestimentos,
    bool PermiteContasAPagar,
    bool PermiteOpenFinance,
    DateTime CriadoEmUtc,
    DateTime AtualizadoEmUtc);

public sealed record ResumoCompartilhamentosResponse(
    IReadOnlyList<CompartilhamentoConcedidoDto> Concedidos,
    IReadOnlyList<CompartilhamentoRecebidoDto> Recebidos);

public sealed record CriarCompartilhamentoRequest(
    string IdentificadorUsuario,
    NivelPermissaoCompartilhamento NivelPermissao,
    bool PermiteInvestimentos,
    bool PermiteContasAPagar,
    bool PermiteOpenFinance);

public sealed record AtualizarCompartilhamentoRequest(
    NivelPermissaoCompartilhamento NivelPermissao,
    bool PermiteInvestimentos,
    bool PermiteContasAPagar,
    bool PermiteOpenFinance);
