using InvestProMax.Domain.Common;
using InvestProMax.Domain.Enums;

namespace InvestProMax.Domain.Entidades;

/// <summary>
/// Representa o compartilhamento de dados financeiros de um usuário titular para outro usuário convidado,
/// com controle por módulo (Investimentos, Contas a pagar, Open Finance) e nível de permissão.
/// </summary>
public class CompartilhamentoCarteira : EntidadeBase
{
    public Guid TitularUsuarioId { get; set; }
    public Guid ConvidadoUsuarioId { get; set; }

    public NivelPermissaoCompartilhamento NivelPermissao { get; set; } = NivelPermissaoCompartilhamento.SomenteLeitura;

    public bool PermiteInvestimentos { get; set; }
    public bool PermiteContasAPagar { get; set; }
    public bool PermiteOpenFinance { get; set; }

    public DateTime CriadoEmUtc { get; set; }
    public DateTime AtualizadoEmUtc { get; set; }

    public Usuario Titular { get; set; } = null!;
    public Usuario Convidado { get; set; } = null!;
}
