using System.Security.Cryptography;
using InvestProMax.Application.Common.Exceptions;
using InvestProMax.Application.Common.Interfaces;
using InvestProMax.Domain.Entidades;

namespace InvestProMax.Application.OpenFinance;

public interface IOpenFinanceService
{
    Task<ResumoOpenFinanceResponse> ObterResumoAsync(CancellationToken ct = default);
    Task<CredencialPluggyResponse> ObterCredencialAsync(CancellationToken ct = default);
    Task<CredencialPluggyResponse> SalvarCredencialAsync(SalvarCredencialPluggyRequest request, CancellationToken ct = default);
    Task RemoverCredencialAsync(CancellationToken ct = default);
    Task<ConnectTokenResponse> CriarConnectTokenAsync(ConnectTokenRequest request, CancellationToken ct = default);
    Task<ConexaoOpenFinanceResponse> RegistrarConexaoAsync(RegistrarConexaoOpenFinanceRequest request, CancellationToken ct = default);
    Task<ConexaoOpenFinanceResponse> AtualizarApelidoAsync(Guid id, AtualizarApelidoConexaoRequest request, CancellationToken ct = default);
    Task RemoverConexaoAsync(Guid id, bool revogarNaPluggy = false, CancellationToken ct = default);
}

public sealed class OpenFinanceService : IOpenFinanceService
{
    private readonly IOpenFinanceProvider _provider;
    private readonly IConexaoOpenFinanceRepository _repository;
    private readonly ICredencialPluggyRepository _credencialRepository;
    private readonly ICriptografiaSegredos _criptografia;
    private readonly IUsuarioLogado _usuarioLogado;

    public OpenFinanceService(
        IOpenFinanceProvider provider,
        IConexaoOpenFinanceRepository repository,
        ICredencialPluggyRepository credencialRepository,
        ICriptografiaSegredos criptografia,
        IUsuarioLogado usuarioLogado)
    {
        _provider = provider;
        _repository = repository;
        _credencialRepository = credencialRepository;
        _criptografia = criptografia;
        _usuarioLogado = usuarioLogado;
    }

    public async Task<ResumoOpenFinanceResponse> ObterResumoAsync(CancellationToken ct = default)
    {
        if (!_criptografia.EstaConfigurada)
        {
            return new ResumoOpenFinanceResponse(
                Configurado: false,
                SaldoTotalConsolidado: 0m,
                TotalBancosConectados: 0,
                TotalContasBancarias: 0,
                ConectoresDisponiveis: [],
                Conexoes: [],
                ServidorConfigurado: false,
                Credencial: null);
        }

        var (entidadeCredencial, credenciais) = await ObterCredenciaisDoUsuarioAsync(ct);
        if (entidadeCredencial is null || credenciais is null)
        {
            return new ResumoOpenFinanceResponse(
                Configurado: false,
                SaldoTotalConsolidado: 0m,
                TotalBancosConectados: 0,
                TotalContasBancarias: 0,
                ConectoresDisponiveis: [],
                Conexoes: [],
                ServidorConfigurado: true,
                Credencial: new CredencialPluggyResponse(false, null, null, null));
        }

        IReadOnlyList<ConectorOpenFinanceDto> conectores;
        try
        {
            conectores = await _provider.ListarConectoresDisponiveisAsync(credenciais, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            conectores = [];
        }

        var itensSincronizados = await SincronizarItensDaPluggyAsync(credenciais, ct);

        var conexoes = await _repository.ListarPorUsuarioAsync(_usuarioLogado.UsuarioId, ct);
        var respostas = new List<ConexaoOpenFinanceResponse>(conexoes.Count);

        foreach (var conexao in conexoes)
        {
            var precisaConsultarItem = !itensSincronizados.Contains(conexao.ItemId);
            respostas.Add(await MontarRespostaConexaoAsync(conexao, credenciais, sincronizarMetadados: precisaConsultarItem, ct));
        }

        var saldoConsolidado = respostas.Sum(c => c.SaldoTotalEmConta);
        var totalContas = respostas.Sum(c => c.Contas.Count);

        return new ResumoOpenFinanceResponse(
            Configurado: true,
            SaldoTotalConsolidado: saldoConsolidado,
            TotalBancosConectados: respostas.Count,
            TotalContasBancarias: totalContas,
            ConectoresDisponiveis: conectores,
            Conexoes: respostas,
            ServidorConfigurado: true,
            Credencial: _usuarioLogado.EstaEmCarteiraCompartilhada
                ? null
                : CriarCredencialResponse(entidadeCredencial, credenciais.ClientSecret));
    }

    public async Task<CredencialPluggyResponse> ObterCredencialAsync(CancellationToken ct = default)
    {
        if (!_criptografia.EstaConfigurada)
        {
            return new CredencialPluggyResponse(false, null, null, null);
        }

        var (entidade, credenciais) = await ObterCredenciaisDoUsuarioAsync(ct);
        if (entidade is null || credenciais is null)
        {
            return new CredencialPluggyResponse(false, null, null, null);
        }

        return CriarCredencialResponse(entidade, credenciais.ClientSecret);
    }

    public async Task<CredencialPluggyResponse> SalvarCredencialAsync(
        SalvarCredencialPluggyRequest request,
        CancellationToken ct = default)
    {
        if (!_criptografia.EstaConfigurada)
        {
            throw new RegraDeNegocioException(
                "Chave de criptografia não configurada no servidor (OpenFinance:ChaveCriptografia).");
        }

        var clientId = request.ClientId.Trim();
        var clientSecret = request.ClientSecret.Trim();
        var credenciais = new PluggyCredenciais(clientId, clientSecret);

        await _provider.ValidarCredenciaisAsync(credenciais, ct);

        var existente = await _credencialRepository.ObterPorUsuarioAsync(_usuarioLogado.UsuarioId, ct);
        var segredoCifrado = _criptografia.Criptografar(clientSecret);
        var agora = DateTime.UtcNow;

        if (existente is null)
        {
            existente = new CredencialPluggy
            {
                UsuarioId = _usuarioLogado.UsuarioId,
                ClientId = clientId,
                ClientSecretCriptografado = segredoCifrado,
                CriadoEmUtc = agora,
                AtualizadoEmUtc = agora
            };

            await _credencialRepository.AdicionarAsync(existente, ct);
        }
        else
        {
            if (!string.Equals(existente.ClientId, clientId, StringComparison.Ordinal))
            {
                await _repository.ZerarDoUsuarioAsync(_usuarioLogado.UsuarioId, ct);
            }

            existente.ClientId = clientId;
            existente.ClientSecretCriptografado = segredoCifrado;
            existente.AtualizadoEmUtc = agora;

            await _credencialRepository.AtualizarAsync(existente, ct);
        }

        await SincronizarItensDaPluggyAsync(credenciais, ct);

        return CriarCredencialResponse(existente, clientSecret);
    }

    public async Task RemoverCredencialAsync(CancellationToken ct = default)
    {
        var existente = await _credencialRepository.ObterPorUsuarioAsync(_usuarioLogado.UsuarioId, ct)
            ?? throw new NaoEncontradoException("Credenciais Pluggy não cadastradas.");

        await _repository.ZerarDoUsuarioAsync(_usuarioLogado.UsuarioId, ct);
        await _credencialRepository.RemoverAsync(existente, ct);
    }

    public async Task<ConnectTokenResponse> CriarConnectTokenAsync(ConnectTokenRequest request, CancellationToken ct = default)
    {
        var credenciais = await GarantirCredenciaisUsuarioAsync(ct);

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
            credenciais,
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
        var credenciais = await GarantirCredenciaisUsuarioAsync(ct);

        var itemId = request.ItemId.Trim();
        var apelidoLimpo = NormalizarApelido(request.ApelidoInstituicao);

        var snapshot = await _provider.ObterItemAsync(credenciais, itemId, ct)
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

        return await MontarRespostaConexaoAsync(conexao, credenciais, sincronizarMetadados: false, ct);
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

        PluggyCredenciais? credenciais = null;
        if (_criptografia.EstaConfigurada)
        {
            (_, credenciais) = await ObterCredenciaisDoUsuarioAsync(ct);
        }

        return await MontarRespostaConexaoAsync(conexao, credenciais, sincronizarMetadados: false, ct);
    }

    public async Task RemoverConexaoAsync(Guid id, bool revogarNaPluggy = false, CancellationToken ct = default)
    {
        var conexao = await _repository.ObterPorIdAsync(id, _usuarioLogado.UsuarioId, ct)
            ?? throw new NaoEncontradoException("Conexão Open Finance não encontrada.");

        if (revogarNaPluggy && _criptografia.EstaConfigurada)
        {
            var (_, credenciais) = await ObterCredenciaisDoUsuarioAsync(ct);
            if (credenciais is not null)
            {
                await _provider.RemoverItemAsync(credenciais, conexao.ItemId, ct);
            }
        }

        await _repository.RemoverAsync(conexao, ct);
    }

    private async Task<HashSet<string>> SincronizarItensDaPluggyAsync(
        PluggyCredenciais credenciais,
        CancellationToken ct)
    {
        var itensSincronizados = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            var itensPluggy = await _provider.ListarItensAsync(credenciais, ct);
            if (itensPluggy.Count == 0)
            {
                return itensSincronizados;
            }

            var locais = await _repository.ListarPorUsuarioAsync(_usuarioLogado.UsuarioId, ct);
            var mapaLocais = locais.ToDictionary(c => c.ItemId, StringComparer.Ordinal);

            foreach (var snapshot in itensPluggy)
            {
                if (string.IsNullOrWhiteSpace(snapshot.ItemId))
                {
                    continue;
                }

                itensSincronizados.Add(snapshot.ItemId);

                if (!mapaLocais.TryGetValue(snapshot.ItemId, out var existente))
                {
                    var nova = new ConexaoOpenFinance
                    {
                        UsuarioId = _usuarioLogado.UsuarioId,
                        ItemId = snapshot.ItemId,
                        ConnectorId = snapshot.ConnectorId,
                        ConectorNome = snapshot.ConectorNome,
                        ImagemUrl = snapshot.ImagemUrl,
                        CorPrimaria = snapshot.CorPrimaria,
                        Status = snapshot.Status,
                        ExecutionStatus = snapshot.ExecutionStatus,
                        UltimaSincronizacaoUtc = snapshot.UltimaSincronizacaoUtc,
                        ConsentimentoExpiraEmUtc = snapshot.ConsentimentoExpiraEmUtc,
                        CriadoEmUtc = DateTime.UtcNow
                    };

                    await _repository.AdicionarAsync(nova, ct);
                    mapaLocais[snapshot.ItemId] = nova;
                }
                else if (HouveMudancaMetadados(existente, snapshot))
                {
                    AplicarSnapshot(existente, snapshot);
                    await _repository.AtualizarAsync(existente, ct);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Falha na descoberta automática não deve bloquear as conexões já persistidas localmente.
        }

        return itensSincronizados;
    }

    private async Task<PluggyCredenciais> GarantirCredenciaisUsuarioAsync(CancellationToken ct)
    {
        if (!_criptografia.EstaConfigurada)
        {
            throw new RegraDeNegocioException(
                "Chave de criptografia não configurada no servidor (OpenFinance:ChaveCriptografia).");
        }

        var (_, credenciais) = await ObterCredenciaisDoUsuarioAsync(ct);
        if (credenciais is null)
        {
            throw new RegraDeNegocioException(
                "Cadastre seu Client ID e Client Secret da Pluggy antes de vincular bancos.");
        }

        return credenciais;
    }

    private async Task<(CredencialPluggy? Entidade, PluggyCredenciais? Credenciais)> ObterCredenciaisDoUsuarioAsync(
        CancellationToken ct)
    {
        var entidade = await _credencialRepository.ObterPorUsuarioAsync(_usuarioLogado.UsuarioId, ct);
        if (entidade is null)
        {
            return (null, null);
        }

        try
        {
            var secret = _criptografia.Descriptografar(entidade.ClientSecretCriptografado);
            return (entidade, new PluggyCredenciais(entidade.ClientId, secret));
        }
        catch (CryptographicException)
        {
            throw new RegraDeNegocioException(
                "Não foi possível ler suas credenciais da Pluggy (a chave de criptografia do servidor mudou). Cadastre o Client ID e o Client Secret novamente.");
        }
    }

    private async Task<ConexaoOpenFinanceResponse> MontarRespostaConexaoAsync(
        ConexaoOpenFinance conexao,
        PluggyCredenciais? credenciais,
        bool sincronizarMetadados,
        CancellationToken ct)
    {
        string? erroConsulta = null;
        IReadOnlyList<ContaBancariaOpenFinanceDto> contas = [];

        if (credenciais is not null)
        {
            try
            {
                if (sincronizarMetadados)
                {
                    var snapshot = await _provider.ObterItemAsync(credenciais, conexao.ItemId, ct);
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

                contas = await _provider.ListarContasBancariasAsync(credenciais, conexao.ItemId, ct);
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

    private static CredencialPluggyResponse CriarCredencialResponse(CredencialPluggy entidade, string secretPlano) =>
        new(
            Cadastrada: true,
            ClientId: entidade.ClientId,
            ClientSecretMascarado: MascararSecret(secretPlano),
            AtualizadoEmUtc: entidade.AtualizadoEmUtc);

    internal static string MascararSecret(string secret)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length < 8)
        {
            return "••••••••";
        }

        var sufixo = secret[^4..];
        if (secret.StartsWith("pluggy_sk_", StringComparison.Ordinal))
        {
            return $"pluggy_sk_••••••••{sufixo}";
        }

        return $"••••••••{sufixo}";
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
            : string.Equals(conexao.ConectorNome, "MeuPluggy", StringComparison.OrdinalIgnoreCase)
                ? contas.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Nome))?.Nome.Trim() ?? conexao.ConectorNome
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
