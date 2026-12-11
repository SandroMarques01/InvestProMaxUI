using InvestProMax.Domain.Common;

namespace InvestProMax.Domain.Entidades;

public class ConexaoOpenFinance : EntidadeBase
{
    public Guid UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    public string ItemId { get; set; } = string.Empty;
    public int ConnectorId { get; set; }
    public string ConectorNome { get; set; } = string.Empty;
    public string? ApelidoInstituicao { get; set; }
    public string? ImagemUrl { get; set; }
    public string? CorPrimaria { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? ExecutionStatus { get; set; }
    public DateTime? UltimaSincronizacaoUtc { get; set; }
    public DateTime? ConsentimentoExpiraEmUtc { get; set; }
    public DateTime CriadoEmUtc { get; set; } = DateTime.UtcNow;
}
