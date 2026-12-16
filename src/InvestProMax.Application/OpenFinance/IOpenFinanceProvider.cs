namespace InvestProMax.Application.OpenFinance;

public sealed record PluggyCredenciais(string ClientId, string ClientSecret)
{
    public override string ToString() => $"PluggyCredenciais {{ ClientId = {ClientId} }}";
}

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
    Task ValidarCredenciaisAsync(PluggyCredenciais credenciais, CancellationToken ct = default);

    Task<string> CriarConnectTokenAsync(
        PluggyCredenciais credenciais,
        Guid usuarioId,
        string? itemId = null,
        string? oauthRedirectUri = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<ConectorOpenFinanceDto>> ListarConectoresDisponiveisAsync(
        PluggyCredenciais credenciais,
        CancellationToken ct = default);

    Task<IReadOnlyList<PluggyItemSnapshot>> ListarItensAsync(
        PluggyCredenciais credenciais,
        CancellationToken ct = default);

    Task<PluggyItemSnapshot?> ObterItemAsync(
        PluggyCredenciais credenciais,
        string itemId,
        CancellationToken ct = default);

    Task<IReadOnlyList<ContaBancariaOpenFinanceDto>> ListarContasBancariasAsync(
        PluggyCredenciais credenciais,
        string itemId,
        CancellationToken ct = default);

    Task RemoverItemAsync(
        PluggyCredenciais credenciais,
        string itemId,
        CancellationToken ct = default);
}
