namespace InvestProMax.Infrastructure.OpenFinance;

public sealed class PluggyOptions
{
    public const string SecaoConfiguracao = "Pluggy";

    public string BaseUrl { get; set; } = "https://api.pluggy.ai";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}
