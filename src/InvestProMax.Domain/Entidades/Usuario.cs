using InvestProMax.Domain.Common;
using InvestProMax.Domain.Enums;

namespace InvestProMax.Domain.Entidades;

public class Usuario : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;

    /// <summary>Novo em relação ao legado — necessário para eventual recuperação de senha.</summary>
    public string Email { get; set; } = string.Empty;

    public string NomeUsuario { get; set; } = string.Empty;

    /// <summary>Saída do BCrypt (já inclui o salt). Nunca armazenar senha em texto puro.</summary>
    public string SenhaHash { get; set; } = string.Empty;

    public bool Ativo { get; set; } = true;

    public StatusCadastroUsuario StatusCadastro { get; set; } = StatusCadastroUsuario.Aprovado;

    /// <summary>Identificador do usuário no Telegram (64-bit), utilizado em integrações como n8n e bots.</summary>
    public long? TelegramId { get; set; }

    public string? GoogleSubject { get; set; }
    public string? CodigoValidacaoTelegram { get; set; }
    public DateTime? CodigoValidacaoTelegramExpiraEmUtc { get; set; }
    public DateTime? CriadoEmUtc { get; set; }
    public DateTime? AprovadoEmUtc { get; set; }

    public ICollection<Papel> Papeis { get; set; } = new List<Papel>();
    public ICollection<Ativo> Ativos { get; set; } = new List<Ativo>();
    public ICollection<Conta> Contas { get; set; } = new List<Conta>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<ConexaoOpenFinance> ConexoesOpenFinance { get; set; } = new List<ConexaoOpenFinance>();
    public CredencialPluggy? CredencialPluggy { get; set; }
    public ICollection<CompartilhamentoCarteira> CompartilhamentosConcedidos { get; set; } = new List<CompartilhamentoCarteira>();
    public ICollection<CompartilhamentoCarteira> CompartilhamentosRecebidos { get; set; } = new List<CompartilhamentoCarteira>();
}
