using InvestProMax.SharedUI.Dtos;

namespace InvestProMax.SharedUI.Auth;

/// <summary>
/// Controla qual carteira está ativa na interface: a carteira do próprio usuário autenticado
/// (CarteiraAtiva == null) ou uma carteira compartilhada recebida de outro titular.
/// </summary>
public sealed class CarteiraContextoState
{
    public IReadOnlyList<CompartilhamentoRecebidoDto> CarteirasDisponiveis { get; private set; } = [];
    public CompartilhamentoRecebidoDto? CarteiraAtiva { get; private set; }
    public int VersaoContexto { get; private set; }

    public bool EstaEmCarteiraCompartilhada => CarteiraAtiva is not null;
    public Guid? TitularAtivoUsuarioId => CarteiraAtiva?.TitularUsuarioId;

    public bool SomenteLeitura =>
        CarteiraAtiva is not null && CarteiraAtiva.NivelPermissao == NivelPermissaoCompartilhamento.SomenteLeitura;

    public bool PodeEditar =>
        CarteiraAtiva is null || CarteiraAtiva.NivelPermissao == NivelPermissaoCompartilhamento.LeituraEEscrita;

    public bool PermiteInvestimentos => CarteiraAtiva is null || CarteiraAtiva.PermiteInvestimentos;
    public bool PermiteContasAPagar => CarteiraAtiva is null || CarteiraAtiva.PermiteContasAPagar;
    public bool PermiteOpenFinance => CarteiraAtiva is null || CarteiraAtiva.PermiteOpenFinance;

    public event Action? MudancaDeContexto;

    public void AtualizarCarteirasDisponiveis(IReadOnlyList<CompartilhamentoRecebidoDto>? recebidos)
    {
        var lista = recebidos ?? [];
        var mudouLista = !CarteirasIguais(CarteirasDisponiveis, lista);
        var contextoResetado = false;

        CarteirasDisponiveis = lista;

        if (CarteiraAtiva is not null)
        {
            var atualizada = lista.FirstOrDefault(c => c.TitularUsuarioId == CarteiraAtiva.TitularUsuarioId);
            if (atualizada is null)
            {
                CarteiraAtiva = null;
                VersaoContexto++;
                contextoResetado = true;
            }
            else if (atualizada != CarteiraAtiva)
            {
                var mudouPermissaoOuModulos =
                    atualizada.NivelPermissao != CarteiraAtiva.NivelPermissao
                    || atualizada.PermiteInvestimentos != CarteiraAtiva.PermiteInvestimentos
                    || atualizada.PermiteContasAPagar != CarteiraAtiva.PermiteContasAPagar
                    || atualizada.PermiteOpenFinance != CarteiraAtiva.PermiteOpenFinance;

                CarteiraAtiva = atualizada;
                if (mudouPermissaoOuModulos)
                {
                    VersaoContexto++;
                    contextoResetado = true;
                }
                else
                {
                    mudouLista = true;
                }
            }
        }

        if (mudouLista || contextoResetado)
        {
            MudancaDeContexto?.Invoke();
        }
    }

    public void SelecionarMinhaCarteira()
    {
        if (CarteiraAtiva is null)
        {
            return;
        }

        CarteiraAtiva = null;
        VersaoContexto++;
        MudancaDeContexto?.Invoke();
    }

    public bool SelecionarCarteiraCompartilhada(Guid titularUsuarioId)
    {
        var encontrada = CarteirasDisponiveis.FirstOrDefault(c => c.TitularUsuarioId == titularUsuarioId);
        if (encontrada is null)
        {
            return false;
        }

        if (CarteiraAtiva?.TitularUsuarioId == titularUsuarioId)
        {
            return true;
        }

        CarteiraAtiva = encontrada;
        VersaoContexto++;
        MudancaDeContexto?.Invoke();
        return true;
    }

    public void Limpar()
    {
        var haviaEstado = CarteirasDisponiveis.Count > 0 || CarteiraAtiva is not null;
        CarteirasDisponiveis = [];
        CarteiraAtiva = null;
        if (haviaEstado)
        {
            VersaoContexto++;
            MudancaDeContexto?.Invoke();
        }
    }

    private static bool CarteirasIguais(
        IReadOnlyList<CompartilhamentoRecebidoDto> atual,
        IReadOnlyList<CompartilhamentoRecebidoDto> nova)
    {
        if (atual.Count != nova.Count)
        {
            return false;
        }

        for (var i = 0; i < atual.Count; i++)
        {
            if (atual[i] != nova[i])
            {
                return false;
            }
        }

        return true;
    }
}
