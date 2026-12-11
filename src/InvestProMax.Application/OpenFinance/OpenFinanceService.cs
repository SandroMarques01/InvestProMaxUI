using InvestProMax.Application.Common.Exceptions;
using InvestProMax.Application.Common.Interfaces;
using InvestProMax.Domain.Entidades;

namespace InvestProMax.Application.OpenFinance;

public interface IOpenFinanceService
{
    Task<ResumoOpenFinanceResponse> ObterResumoAsync(CancellationToken ct = default);
    Task<ConnectTokenResponse> CriarConnectTokenAsync(ConnectTokenRequest request, CancellationToken ct = default);
    Task<ConexaoOpenFinanceResponse> RegistrarConexaoAsync(RegistrarConexaoOpenFinanceRequest request, CancellationToken ct = default);
    Task<ConexaoOpenFinanceResponse> AtualizarApelidoAsync(Guid id, AtualizarApelidoConexaoRequest request, CancellationToken ct = default);
    Task RemoverConexaoAsync(Guid id, bool revogarNaPluggy = false, CancellationToken ct = default);
}

public sealed class OpenFinanceService : IOpenFinanceService
{
    private readonly IOpenFinanceProvider _provider;
    private readonly IConexaoOpenFinanceRepository _repository;
    private readonly IUsuarioLogado _usuarioLogado;

    public OpenFinanceService(
        IOpenFinanceProvider provider,
        IConexaoOpenFinanceRepository repository,
        IUsuarioLogado usuarioLogado)
    {
        _provider = provider;
        _repository = repository;
        _usuarioLogado = usuarioLogado;
    }

    public async Task<ResumoOpenFinanceResponse> ObterResumoAsync(CancellationToken ct = default)
    {
        if (!_provider.EstaConfigurado)
        {
            return new ResumoOpenFinanceResponse(
                Configurado: false,
                SaldoTotalConsolidado: 0m,
                TotalBancosConectados: 0,
                TotalContasBancarias: 0,
                ConectoresDisponiveis: [],
                Conexoes: []);
        }

        IReadOnlyList<ConectorOpenFinanceDto> conectores;
        try
        {
            conectores = await _provider.ListarConectoresDisponiveisAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            conectores = [];
        }

        var conexoes = await _repository.ListarPorUsuarioAsync(_usuarioLogado.UsuarioId, ct);
        var respostas = new List<ConexaoOpenFinanceResponse>(conexoes.Count);

        foreach (var conexao in conexoes)
        {
            respostas.Add(await MontarRespostaConexaoAsync(conexao, sincronizarMetadados: true, ct));
        }

        var saldoConsolidado = respostas.Sum(c => c.SaldoTotalEmConta);
        var totalContas = respostas.Sum(c => c.Contas.Count);

        return new ResumoOpenFinanceResponse(
            Configurado: true,
            SaldoTotalConsolidado: saldoConsolidado,
            TotalBancosConectados: respostas.Count,
            TotalContasBancarias: totalContas,
            ConectoresDisponiveis: conectores,
            Conexoes: respostas);
    }

    public async Task<ConnectTokenResponse> CriarConnectTokenAsync(ConnectTokenRequest request, CancellationToken ct = default)
    {
        GarantirProvedorConfigurado();

        string? itemId = null;
        if (!string.IsNullOrWhiteSpace(request.ItemId))
        {
            itemId = request.ItemId.Trim();
            var existente = await _repository.ObterPorItemIdAsync(itemId, _usuarioLogado.UsuarioId, ct);
            if (existente is null)
            {
                throw new NaoEncontradoException("Conexão Open Finance não encontrada para este usuário.");
            }
        }

        var oauthRedirectUri = string.IsNullOrWhiteSpace(request.OauthRedirectUri)
            ? null
            : request.OauthRedirectUri.Trim();

        var accessToken = await _provider.CriarConnectTokenAsync(
            _usuarioLogado.UsuarioId,
            itemId,
            oauthRedirectUri,
            ct);

        return new ConnectTokenResponse(accessToken);
    }

    public async Task<ConexaoOpenFinanceResponse> RegistrarConexaoAsync(
        RegistrarConexaoOpenFinanceRequest request,
        CancellationToken ct = default)
    {
        GarantirProvedorConfigurado();

        var itemId = request.ItemId.Trim();
        var apelidoLimpo = NormalizarApelido(request.ApelidoInstituicao);

        var snapshot = await _provider.ObterItemAsync(itemId, ct)
            ?? throw new NaoEncontradoException("Conexão (Item) não encontrada na Pluggy.");

        var existente = await _repository.ObterPorItemIdAsync(itemId, _usuarioLogado.UsuarioId, ct);
        ConexaoOpenFinance conexao;

        if (existente is null)
        {
            conexao = new ConexaoOpenFinance
            {
                UsuarioId = _usuarioLogado.UsuarioId,
                ItemId = snapshot.ItemId,
                ConnectorId = snapshot.ConnectorId,
                ConectorNome = snapshot.ConectorNome,
                ApelidoInstituicao = apelidoLimpo,
                ImagemUrl = snapshot.ImagemUrl,
                CorPrimaria = snapshot.CorPrimaria,
                Status = snapshot.Status,
                ExecutionStatus = snapshot.ExecutionStatus,
                UltimaSincronizacaoUtc = snapshot.UltimaSincronizacaoUtc,
                ConsentimentoExpiraEmUtc = snapshot.ConsentimentoExpiraEmUtc,
                CriadoEmUtc = DateTime.UtcNow
            };

            await _repository.AdicionarAsync(conexao, ct);
        }
        else
        {
            AplicarSnapshot(existente, snapshot);
            if (apelidoLimpo is not null)
            {
                existente.ApelidoInstituicao = apelidoLimpo;
            }

            await _repository.AtualizarAsync(existente, ct);
            conexao = existente;
        }

        return await MontarRespostaConexaoAsync(conexao, sincronizarMetadados: false, ct);
    }

    public async Task<ConexaoOpenFinanceResponse> AtualizarApelidoAsync(
        Guid id,
        AtualizarApelidoConexaoRequest request,
        CancellationToken ct = default)
    {
        var conexao = await _repository.ObterPorIdAsync(id, _usuarioLogado.UsuarioId, ct)
            ?? throw new NaoEncontradoException("Conexão Open Finance não encontrada.");

        conexao.ApelidoInstituicao = NormalizarApelido(request.ApelidoInstituicao);
        await _repository.AtualizarAsync(conexao, ct);

        return await MontarRespostaConexaoAsync(conexao, sincronizarMetadados: false, ct);
    }

    public async Task RemoverConexaoAsync(Guid id, bool revogarNaPluggy = false, CancellationToken ct = default)
    {
        var conexao = await _repository.ObterPorIdAsync(id, _usuarioLogado.UsuarioId, ct)
            ?? throw new NaoEncontradoException("Conexão Open Finance não encontrada.");

        if (revogarNaPluggy && _provider.EstaConfigurado)
        {
            await _provider.RemoverItemAsync(conexao.ItemId, ct);
        }

        await _repository.RemoverAsync(conexao, ct);
    }

    private async Task<ConexaoOpenFinanceResponse> MontarRespostaConexaoAsync(
        ConexaoOpenFinance conexao,
        bool sincronizarMetadados,
        CancellationToken ct)
    {
        string? erroConsulta = null;
        IReadOnlyList<ContaBancariaOpenFinanceDto> contas = [];

        if (_provider.EstaConfigurado)
        {
            try
            {
                if (sincronizarMetadados)
                {
                    var snapshot = await _provider.ObterItemAsync(conexao.ItemId, ct);
                    if (snapshot is null)
                    {
                        erroConsulta = "Conexão não localizada na Pluggy. Ela pode ter sido removida ou expirada.";
                        return CriarResponse(conexao, contas, erroConsulta);
                    }

                    if (HouveMudancaMetadados(conexao, snapshot))
                    {
                        AplicarSnapshot(conexao, snapshot);
                        await _repository.AtualizarAsync(conexao, ct);
                    }
                }

                contas = await _provider.ListarContasBancariasAsync(conexao.ItemId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                erroConsulta = $"Não foi possível consultar os saldos deste banco: {ex.Message}";
            }
        }

        return CriarResponse(conexao, contas, erroConsulta);
    }

    private static ConexaoOpenFinanceResponse CriarResponse(
        ConexaoOpenFinance conexao,
        IReadOnlyList<ContaBancariaOpenFinanceDto> contas,
        string? erroConsulta)
    {
        var saldoTotal = contas
            .Where(c => string.IsNullOrWhiteSpace(c.Moeda) || string.Equals(c.Moeda, "BRL", StringComparison.OrdinalIgnoreCase))
            .Sum(c => c.Saldo);

        var nomeExibicao = !string.IsNullOrWhiteSpace(conexao.ApelidoInstituicao)
            ? conexao.ApelidoInstituicao
            : conexao.ConectorNome;

        return new ConexaoOpenFinanceResponse(
            Id: conexao.Id,
            ItemId: conexao.ItemId,
            ConnectorId: conexao.ConnectorId,
            ConectorNome: conexao.ConectorNome,
            ApelidoInstituicao: conexao.ApelidoInstituicao,
            NomeExibicao: nomeExibicao,
            ImagemUrl: conexao.ImagemUrl,
            CorPrimaria: conexao.CorPrimaria,
            Status: conexao.Status,
            ExecutionStatus: conexao.ExecutionStatus,
            UltimaSincronizacaoUtc: conexao.UltimaSincronizacaoUtc,
            ConsentimentoExpiraEmUtc: conexao.ConsentimentoExpiraEmUtc,
            CriadoEmUtc: conexao.CriadoEmUtc,
            SaldoTotalEmConta: saldoTotal,
            ErroConsultaContas: erroConsulta,
            Contas: contas);
    }

    private void GarantirProvedorConfigurado()
    {
        if (!_provider.EstaConfigurado)
        {
            throw new RegraDeNegocioException(
                "Integração Pluggy não configurada no servidor (Pluggy:ClientId / Pluggy:ClientSecret).");
        }
    }

    private static string? NormalizarApelido(string? apelido) =>
        string.IsNullOrWhiteSpace(apelido) ? null : apelido.Trim();

    private static bool HouveMudancaMetadados(ConexaoOpenFinance conexao, PluggyItemSnapshot snapshot) =>
        conexao.ConnectorId != snapshot.ConnectorId
        || !string.Equals(conexao.ConectorNome, snapshot.ConectorNome, StringComparison.Ordinal)
        || !string.Equals(conexao.ImagemUrl, snapshot.ImagemUrl, StringComparison.Ordinal)
        || !string.Equals(conexao.CorPrimaria, snapshot.CorPrimaria, StringComparison.Ordinal)
        || !string.Equals(conexao.Status, snapshot.Status, StringComparison.Ordinal)
        || !string.Equals(conexao.ExecutionStatus, snapshot.ExecutionStatus, StringComparison.Ordinal)
        || conexao.UltimaSincronizacaoUtc != snapshot.UltimaSincronizacaoUtc
        || conexao.ConsentimentoExpiraEmUtc != snapshot.ConsentimentoExpiraEmUtc;

    private static void AplicarSnapshot(ConexaoOpenFinance conexao, PluggyItemSnapshot snapshot)
    {
        conexao.ConnectorId = snapshot.ConnectorId;
        conexao.ConectorNome = snapshot.ConectorNome;
        conexao.ImagemUrl = snapshot.ImagemUrl;
        conexao.CorPrimaria = snapshot.CorPrimaria;
        conexao.Status = snapshot.Status;
        conexao.ExecutionStatus = snapshot.ExecutionStatus;
        conexao.UltimaSincronizacaoUtc = snapshot.UltimaSincronizacaoUtc;
        conexao.ConsentimentoExpiraEmUtc = snapshot.ConsentimentoExpiraEmUtc;
    }
}
