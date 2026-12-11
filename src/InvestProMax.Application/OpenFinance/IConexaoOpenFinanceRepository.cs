using InvestProMax.Domain.Entidades;

namespace InvestProMax.Application.OpenFinance;

public interface IConexaoOpenFinanceRepository
{
    Task<IReadOnlyList<ConexaoOpenFinance>> ListarPorUsuarioAsync(Guid usuarioId, CancellationToken ct = default);
    Task<ConexaoOpenFinance?> ObterPorIdAsync(Guid id, Guid usuarioId, CancellationToken ct = default);
    Task<ConexaoOpenFinance?> ObterPorItemIdAsync(string itemId, Guid usuarioId, CancellationToken ct = default);
    Task AdicionarAsync(ConexaoOpenFinance conexao, CancellationToken ct = default);
    Task AtualizarAsync(ConexaoOpenFinance conexao, CancellationToken ct = default);
    Task RemoverAsync(ConexaoOpenFinance conexao, CancellationToken ct = default);
    Task ZerarDoUsuarioAsync(Guid usuarioId, CancellationToken ct = default);
}
