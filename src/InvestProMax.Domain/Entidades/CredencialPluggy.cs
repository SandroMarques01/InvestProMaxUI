using InvestProMax.Domain.Common;

namespace InvestProMax.Domain.Entidades;

public class CredencialPluggy : EntidadeBase
{
    public Guid UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecretCriptografado { get; set; } = string.Empty;
    public DateTime CriadoEmUtc { get; set; } = DateTime.UtcNow;
    public DateTime AtualizadoEmUtc { get; set; } = DateTime.UtcNow;
}
