namespace InvestProMax.Application.Common.Interfaces;

/// <summary>
/// Dá acesso ao UsuarioId efetivo da carteira em consulta/edição e ao UsuarioAutenticadoId
/// extraído do token JWT. Quando não há carteira compartilhada selecionada, ambos coincidem.
/// Usado por toda regra/consulta que precisa aplicar o isolamento por usuário (regra 10,
/// seção 6) — nunca deve vir de um parâmetro arbitrário enviado pelo cliente.
/// Implementado na Api (lendo HttpContext.User e o contexto validado pelo middleware)
/// para a Application não depender de ASP.NET Core diretamente.
/// </summary>
public interface IUsuarioLogado
{
    Guid UsuarioId { get; }
    bool EstaAutenticado { get; }
    Guid UsuarioAutenticadoId => UsuarioId;
    bool EstaEmCarteiraCompartilhada => UsuarioId != UsuarioAutenticadoId;
}
