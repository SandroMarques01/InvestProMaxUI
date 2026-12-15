using InvestProMax.Domain.Entidades;

namespace InvestProMax.Application.OpenFinance;

public interface ICredencialPluggyRepository
{
    Task<CredencialPluggy?> ObterPorUsuarioAsync(Guid usuarioId, CancellationToken ct = default);
    Task AdicionarAsync(CredencialPluggy credencial, CancellationToken ct = default);
    Task AtualizarAsync(CredencialPluggy credencial, CancellationToken ct = default);
    Task RemoverAsync(CredencialPluggy credencial, CancellationToken ct = default);
    Task ZerarDoUsuarioAsync(Guid usuarioId, CancellationToken ct = default);
}
