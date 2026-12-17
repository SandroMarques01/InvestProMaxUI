using InvestProMax.Domain.Entidades;

namespace InvestProMax.Application.Compartilhamento;

public interface ICompartilhamentoCarteiraRepository
{
    Task<CompartilhamentoCarteira?> ObterPorIdAsync(Guid id, CancellationToken ct = default);
    Task<CompartilhamentoCarteira?> ObterPorParAsync(Guid titularUsuarioId, Guid convidadoUsuarioId, CancellationToken ct = default);
    Task<CompartilhamentoCarteira?> ObterAtivoPorParAsync(Guid titularUsuarioId, Guid convidadoUsuarioId, CancellationToken ct = default);
    Task<IReadOnlyList<CompartilhamentoCarteira>> ListarConcedidosAsync(Guid titularUsuarioId, CancellationToken ct = default);
    Task<IReadOnlyList<CompartilhamentoCarteira>> ListarRecebidosAsync(Guid convidadoUsuarioId, CancellationToken ct = default);
    Task AdicionarAsync(CompartilhamentoCarteira entity, CancellationToken ct = default);
    Task AtualizarAsync(CompartilhamentoCarteira entity, CancellationToken ct = default);
    Task RemoverAsync(CompartilhamentoCarteira entity, CancellationToken ct = default);
}
