using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using InvestProMax.Application.Common.Exceptions;
using InvestProMax.Application.OpenFinance;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace InvestProMax.Infrastructure.OpenFinance;

public sealed class PluggyOpenFinanceProvider : IOpenFinanceProvider
{
    private const string CacheApiKeyPrefix = "pluggy:api_key:";
    private const string CacheConnectorsKey = "pluggy:connectors";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly SemaphoreSlim AuthLock = new(1, 1);

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<PluggyOpenFinanceProvider> _logger;

    public PluggyOpenFinanceProvider(
        HttpClient http,
        IMemoryCache cache,
        ILogger<PluggyOpenFinanceProvider> logger)
    {
        _http = http;
        _cache = cache;
        _logger = logger;
    }

    public async Task ValidarCredenciaisAsync(PluggyCredenciais credenciais, CancellationToken ct = default)
    {
        var cacheKey = ObterChaveCacheApiKey(credenciais);
        await AutenticarNaPluggyAsync(credenciais, cacheKey, validarExplicitamente: true, ct);
    }

    public async Task<string> CriarConnectTokenAsync(
        PluggyCredenciais credenciais,
        Guid usuarioId,
        string? itemId = null,
        string? oauthRedirectUri = null,
        CancellationToken ct = default)
    {
        var payload = new PluggyConnectTokenRequest(
            ItemId: string.IsNullOrWhiteSpace(itemId) ? null : itemId.Trim(),
            Options: new PluggyConnectTokenOptions(
                ClientUserId: usuarioId.ToString("D"),
                OauthRedirectUri: string.IsNullOrWhiteSpace(oauthRedirectUri) ? null : oauthRedirectUri.Trim(),
                AvoidDuplicates: string.IsNullOrWhiteSpace(itemId) ? true : null));

        var resposta = await EnviarAutenticadoAsync<PluggyConnectTokenResponse>(
            credenciais,
            HttpMethod.Post,
            "connect_token",
            payload,
            ct);

        if (string.IsNullOrWhiteSpace(resposta?.AccessToken))
        {
            throw new RegraDeNegocioException("A Pluggy não retornou um Connect Token válido.");
        }

        return resposta.AccessToken;
    }

    public async Task<IReadOnlyList<ConectorOpenFinanceDto>> ListarConectoresDisponiveisAsync(
        PluggyCredenciais credenciais,
        CancellationToken ct = default)
    {
        var cacheKey = $"{CacheConnectorsKey}:{credenciais.ClientId}";
        if (_cache.TryGetValue(cacheKey, out IReadOnlyList<ConectorOpenFinanceDto>? emCache) && emCache is not null)
        {
            return emCache;
        }

        var resposta = await EnviarAutenticadoAsync<PluggyPagedResponse<PluggyConnectorDto>>(
            credenciais,
            HttpMethod.Get,
            "connectors",
            null,
            ct);

        var lista = (resposta?.Results ?? [])
            .Where(c => !c.IsSandbox && (string.Equals(c.Country, "BR", StringComparison.OrdinalIgnoreCase) || c.Id == 200))
            .Select(c =>
            {
                var ehMeuPluggy = c.Id == 200 || string.Equals(c.Name, "MeuPluggy", StringComparison.OrdinalIgnoreCase);
                return new ConectorOpenFinanceDto(
                    Id: c.Id,
                    Nome: c.Name ?? $"Conector {c.Id}",
                    Tipo: c.Type ?? "PERSONAL_BANK",
                    EhOpenFinance: c.IsOpenFinance || ehMeuPluggy,
                    EhMeuPluggy: ehMeuPluggy,
                    ImagemUrl: c.ImageUrl,
                    CorPrimaria: c.PrimaryColor,
                    InstituicaoUrl: c.InstitutionUrl,
                    StatusSaude: c.Health?.Status,
                    Produtos: c.Products ?? []);
            })
            .OrderByDescending(c => c.EhMeuPluggy)
            .ThenBy(c => c.Nome, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _cache.Set(cacheKey, (IReadOnlyList<ConectorOpenFinanceDto>)lista, TimeSpan.FromMinutes(10));
        return lista;
    }

    public async Task<IReadOnlyList<PluggyItemSnapshot>> ListarItensAsync(
        PluggyCredenciais credenciais,
        CancellationToken ct = default)
    {
        const int maxPaginas = 20;
        var resultado = new List<PluggyItemSnapshot>();
        string? proximaRota = "v2/items";
        var paginas = 0;

        while (!string.IsNullOrWhiteSpace(proximaRota) && paginas < maxPaginas)
        {
            using var resposta = await EnviarHttpAutenticadoAsync(
                credenciais,
                HttpMethod.Get,
                proximaRota,
                null,
                ct);

            if (resposta.StatusCode == HttpStatusCode.Forbidden)
            {
                return [];
            }

            await GarantirSucessoAsync(resposta, ct);

            var pagina = await resposta.Content.ReadFromJsonAsync<PluggyCursorPagedResponse<PluggyItemDto>>(JsonOptions, ct);
            if (pagina?.Results is { Count: > 0 })
            {
                foreach (var item in pagina.Results)
                {
                    if (!string.IsNullOrWhiteSpace(item.Id))
                    {
                        resultado.Add(MapearItem(item));
                    }
                }
            }

            proximaRota = NormalizarProximaPagina(pagina?.Next);
            paginas++;
        }

        return resultado;
    }

    public async Task<PluggyItemSnapshot?> ObterItemAsync(
        PluggyCredenciais credenciais,
        string itemId,
        CancellationToken ct = default)
    {
        using var resposta = await EnviarHttpAutenticadoAsync(
            credenciais,
            HttpMethod.Get,
            $"items/{Uri.EscapeDataString(itemId)}",
            null,
            ct);

        if (resposta.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await GarantirSucessoAsync(resposta, ct);

        var item = await resposta.Content.ReadFromJsonAsync<PluggyItemDto>(JsonOptions, ct);
        if (item is null || string.IsNullOrWhiteSpace(item.Id))
        {
            return null;
        }

        return MapearItem(item);
    }

    private static PluggyItemSnapshot MapearItem(PluggyItemDto item) =>
        new(
            ItemId: item.Id!,
            ConnectorId: item.Connector?.Id ?? 0,
            ConectorNome: item.Connector?.Name ?? "Instituição Open Finance",
            ImagemUrl: item.Connector?.ImageUrl,
            CorPrimaria: item.Connector?.PrimaryColor,
            Status: item.Status ?? "UNKNOWN",
            ExecutionStatus: item.ExecutionStatus,
            UltimaSincronizacaoUtc: item.LastUpdatedAt,
            ConsentimentoExpiraEmUtc: item.ConsentExpiresAt is { Year: < 9999 } expira ? expira : null);

    private static string? NormalizarProximaPagina(string? next)
    {
        if (string.IsNullOrWhiteSpace(next))
        {
            return null;
        }

        var trimmed = next.Trim();
        if (trimmed.StartsWith("?", StringComparison.Ordinal))
        {
            return $"v2/items{trimmed}";
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var abs))
        {
            return abs.PathAndQuery.TrimStart('/');
        }

        return trimmed.TrimStart('/');
    }

    public async Task<IReadOnlyList<ContaBancariaOpenFinanceDto>> ListarContasBancariasAsync(
        PluggyCredenciais credenciais,
        string itemId,
        CancellationToken ct = default)
    {
        var url = $"accounts?itemId={Uri.EscapeDataString(itemId)}&type=BANK";
        var resposta = await EnviarAutenticadoAsync<PluggyPagedResponse<PluggyAccountDto>>(
            credenciais,
            HttpMethod.Get,
            url,
            null,
            ct);

        return (resposta?.Results ?? [])
            .Where(a => string.Equals(a.Type, "BANK", StringComparison.OrdinalIgnoreCase))
            .Select(a => new ContaBancariaOpenFinanceDto(
                AccountId: a.Id ?? string.Empty,
                Nome: a.Name ?? "Conta Bancária",
                NomeMarketing: a.MarketingName,
                Subtipo: a.Subtype ?? "CHECKING_ACCOUNT",
                Numero: a.Number,
                AgenciaConta: a.BankData?.TransferNumber ?? a.Number,
                Moeda: string.IsNullOrWhiteSpace(a.CurrencyCode) ? "BRL" : a.CurrencyCode!,
                Saldo: a.Balance ?? 0m,
                SaldoContabil: a.BankData?.ClosingBalance,
                SaldoInvestidoAutomatico: a.BankData?.AutomaticallyInvestedBalance,
                Titular: a.Owner))
            .ToList();
    }

    public async Task RemoverItemAsync(
        PluggyCredenciais credenciais,
        string itemId,
        CancellationToken ct = default)
    {
        using var resposta = await EnviarHttpAutenticadoAsync(
            credenciais,
            HttpMethod.Delete,
            $"items/{Uri.EscapeDataString(itemId)}",
            null,
            ct);

        if (resposta.StatusCode == HttpStatusCode.NotFound)
        {
            return;
        }

        await GarantirSucessoAsync(resposta, ct);
    }

    private async Task<T?> EnviarAutenticadoAsync<T>(
        PluggyCredenciais credenciais,
        HttpMethod metodo,
        string caminho,
        object? body,
        CancellationToken ct)
    {
        using var resposta = await EnviarHttpAutenticadoAsync(credenciais, metodo, caminho, body, ct);
        await GarantirSucessoAsync(resposta, ct);
        return await resposta.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
    }

    private async Task<HttpResponseMessage> EnviarHttpAutenticadoAsync(
        PluggyCredenciais credenciais,
        HttpMethod metodo,
        string caminho,
        object? body,
        CancellationToken ct)
    {
        var apiKey = await ObterApiKeyAsync(credenciais, forcarRenovacao: false, ct);
        var resposta = await EnviarUmaVezAsync(metodo, caminho, body, apiKey, ct);

        if (resposta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            resposta.Dispose();
            apiKey = await ObterApiKeyAsync(credenciais, forcarRenovacao: true, ct);
            resposta = await EnviarUmaVezAsync(metodo, caminho, body, apiKey, ct);
        }

        return resposta;
    }

    private async Task<HttpResponseMessage> EnviarUmaVezAsync(
        HttpMethod metodo,
        string caminho,
        object? body,
        string apiKey,
        CancellationToken ct)
    {
        using var req = new HttpRequestMessage(metodo, caminho);
        req.Headers.TryAddWithoutValidation("X-API-KEY", apiKey);

        if (body is not null)
        {
            req.Content = JsonContent.Create(body, options: JsonOptions);
        }

        return await _http.SendAsync(req, ct);
    }

    private async Task<string> ObterApiKeyAsync(
        PluggyCredenciais credenciais,
        bool forcarRenovacao,
        CancellationToken ct)
    {
        var cacheKey = ObterChaveCacheApiKey(credenciais);
        if (!forcarRenovacao && _cache.TryGetValue(cacheKey, out string? apiKeyEmCache) && !string.IsNullOrWhiteSpace(apiKeyEmCache))
        {
            return apiKeyEmCache;
        }

        await AuthLock.WaitAsync(ct);
        try
        {
            if (!forcarRenovacao && _cache.TryGetValue(cacheKey, out apiKeyEmCache) && !string.IsNullOrWhiteSpace(apiKeyEmCache))
            {
                return apiKeyEmCache;
            }

            return await AutenticarNaPluggyAsync(credenciais, cacheKey, validarExplicitamente: false, ct);
        }
        finally
        {
            AuthLock.Release();
        }
    }

    private async Task<string> AutenticarNaPluggyAsync(
        PluggyCredenciais credenciais,
        string cacheKey,
        bool validarExplicitamente,
        CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "auth");
        req.Content = JsonContent.Create(new PluggyAuthRequest(credenciais.ClientId, credenciais.ClientSecret), options: JsonOptions);

        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            var detalhe = await LerMensagemErroAsync(resp, ct);
            _logger.LogWarning("Falha na autenticação com a Pluggy ({Status}): {Detalhe}", (int)resp.StatusCode, detalhe);

            if (validarExplicitamente && resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new RegraDeNegocioException("Client ID ou Client Secret inválidos na Pluggy.");
            }

            throw new RegraDeNegocioException($"Falha ao autenticar na API da Pluggy ({(int)resp.StatusCode}): {detalhe}");
        }

        var authResp = await resp.Content.ReadFromJsonAsync<PluggyAuthResponse>(JsonOptions, ct);
        if (string.IsNullOrWhiteSpace(authResp?.ApiKey))
        {
            throw new RegraDeNegocioException("A Pluggy não retornou uma API Key válida.");
        }

        // API Key da Pluggy expira em 2 horas; cacheia por 110 minutos com folga.
        _cache.Set(cacheKey, authResp.ApiKey, TimeSpan.FromMinutes(110));
        return authResp.ApiKey;
    }

    private static string ObterChaveCacheApiKey(PluggyCredenciais credenciais)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{credenciais.ClientId}\n{credenciais.ClientSecret}"));
        return CacheApiKeyPrefix + Convert.ToHexString(hash);
    }

    private async Task GarantirSucessoAsync(HttpResponseMessage resposta, CancellationToken ct)
    {
        if (resposta.IsSuccessStatusCode)
        {
            return;
        }

        var detalhe = await LerMensagemErroAsync(resposta, ct);
        _logger.LogWarning("Erro na chamada à Pluggy ({Status} {Url}): {Detalhe}",
            (int)resposta.StatusCode, resposta.RequestMessage?.RequestUri?.PathAndQuery, detalhe);

        throw new RegraDeNegocioException($"Erro na API da Pluggy ({(int)resposta.StatusCode}): {detalhe}");
    }

    private static async Task<string> LerMensagemErroAsync(HttpResponseMessage resposta, CancellationToken ct)
    {
        try
        {
            var texto = await resposta.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(texto))
            {
                return resposta.ReasonPhrase ?? "Erro desconhecido";
            }

            using var doc = JsonDocument.Parse(texto);
            if (doc.RootElement.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
            {
                return msg.GetString() ?? texto;
            }

            return texto.Length > 300 ? texto[..300] : texto;
        }
        catch
        {
            return resposta.ReasonPhrase ?? "Erro desconhecido";
        }
    }

    private sealed record PluggyAuthRequest(string ClientId, string ClientSecret);
    private sealed record PluggyAuthResponse(string? ApiKey);

    private sealed record PluggyConnectTokenRequest(string? ItemId, PluggyConnectTokenOptions? Options);
    private sealed record PluggyConnectTokenOptions(string ClientUserId, string? OauthRedirectUri, bool? AvoidDuplicates);
    private sealed record PluggyConnectTokenResponse(string? AccessToken);

    private sealed record PluggyPagedResponse<T>(List<T>? Results);
    private sealed record PluggyCursorPagedResponse<T>(List<T>? Results, string? Next);

    private sealed record PluggyConnectorHealthDto(string? Status);

    private sealed record PluggyConnectorDto(
        int Id,
        string? Name,
        string? Type,
        string? Country,
        string? PrimaryColor,
        string? ImageUrl,
        string? InstitutionUrl,
        bool IsOpenFinance,
        bool IsSandbox,
        PluggyConnectorHealthDto? Health,
        List<string>? Products);

    private sealed record PluggyItemDto(
        string? Id,
        PluggyConnectorDto? Connector,
        string? Status,
        string? ExecutionStatus,
        DateTime? LastUpdatedAt,
        DateTime? ConsentExpiresAt);

    private sealed record PluggyBankDataDto(
        string? TransferNumber,
        decimal? ClosingBalance,
        decimal? AutomaticallyInvestedBalance);

    private sealed record PluggyAccountDto(
        string? Id,
        string? Type,
        string? Subtype,
        string? Number,
        string? Name,
        string? MarketingName,
        decimal? Balance,
        string? CurrencyCode,
        string? Owner,
        PluggyBankDataDto? BankData);
}
