namespace InvestProMax.Application.OpenFinance;

public sealed record ConnectTokenRequest(
    string? ItemId = null,
    string? OauthRedirectUri = null);

public sealed record ConnectTokenResponse(string AccessToken);

public sealed record RegistrarConexaoOpenFinanceRequest(
    string ItemId,
    string? ApelidoInstituicao = null);

public sealed record AtualizarApelidoConexaoRequest(string? ApelidoInstituicao);

public sealed record SalvarCredencialPluggyRequest(
    string ClientId,
    string ClientSecret);

public sealed record CredencialPluggyResponse(
    bool Cadastrada,
    string? ClientId,
    string? ClientSecretMascarado,
    DateTime? AtualizadoEmUtc);

public sealed record ConectorOpenFinanceDto(
    int Id,
    string Nome,
    string Tipo,
    bool EhOpenFinance,
    bool EhMeuPluggy,
    string? ImagemUrl,
    string? CorPrimaria,
    string? InstituicaoUrl,
    string? StatusSaude,
    IReadOnlyList<string> Produtos);

public sealed record ContaBancariaOpenFinanceDto(
    string AccountId,
    string Nome,
    string? NomeMarketing,
    string Subtipo,
    string? Numero,
    string? AgenciaConta,
    string Moeda,
    decimal Saldo,
    decimal? SaldoContabil,
    decimal? SaldoInvestidoAutomatico,
    string? Titular);

public sealed record ConexaoOpenFinanceResponse(
    Guid Id,
    string ItemId,
    int ConnectorId,
    string ConectorNome,
    string? ApelidoInstituicao,
    string NomeExibicao,
    string? ImagemUrl,
    string? CorPrimaria,
    string Status,
    string? ExecutionStatus,
    DateTime? UltimaSincronizacaoUtc,
    DateTime? ConsentimentoExpiraEmUtc,
    DateTime CriadoEmUtc,
    decimal SaldoTotalEmConta,
    string? ErroConsultaContas,
    IReadOnlyList<ContaBancariaOpenFinanceDto> Contas);

public sealed record ResumoOpenFinanceResponse(
    bool Configurado,
    decimal SaldoTotalConsolidado,
    int TotalBancosConectados,
    int TotalContasBancarias,
    IReadOnlyList<ConectorOpenFinanceDto> ConectoresDisponiveis,
    IReadOnlyList<ConexaoOpenFinanceResponse> Conexoes,
    bool ServidorConfigurado = false,
    CredencialPluggyResponse? Credencial = null);
