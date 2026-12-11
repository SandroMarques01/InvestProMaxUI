namespace InvestProMax.Application.OpenFinance;

public sealed record PluggyItemSnapshot(
    string ItemId,
    int ConnectorId,
    string ConectorNome,
    string? ImagemUrl,
    string? CorPrimaria,
    string Status,
    string? ExecutionStatus,
    DateTime? UltimaSincronizacaoUtc,
    DateTime? ConsentimentoExpiraEmUtc);

public interface IOpenFinanceProvider
{
    bool EstaConfigurado { get; }

    Task<string> CriarConnectTokenAsync(
        Guid usuarioId,
        string? itemId = null,
        string? oauthRedirectUri = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<ConectorOpenFinanceDto>> ListarConectoresDisponiveisAsync(CancellationToken ct = default);

    Task<PluggyItemSnapshot?> ObterItemAsync(string itemId, CancellationToken ct = default);

    Task<IReadOnlyList<ContaBancariaOpenFinanceDto>> ListarContasBancariasAsync(string itemId, CancellationToken ct = default);

    Task RemoverItemAsync(string itemId, CancellationToken ct = default);
}
