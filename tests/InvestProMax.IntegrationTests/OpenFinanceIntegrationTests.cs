using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FluentAssertions;
using InvestProMax.Application.Auth;
using InvestProMax.Application.Common.Exceptions;
using InvestProMax.Application.Common.Interfaces;
using InvestProMax.Application.OpenFinance;
using InvestProMax.Domain.Entidades;
using InvestProMax.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace InvestProMax.IntegrationTests;

public class OpenFinanceIntegrationTests : IClassFixture<OpenFinanceIntegrationTests.OpenFinanceWebFactory>
{
    private readonly OpenFinanceWebFactory _fabrica;

    public OpenFinanceIntegrationTests(OpenFinanceWebFactory fabrica) => _fabrica = fabrica;

    [Fact]
    public async Task Fluxo_completo_credenciais_por_usuario_e_isolamento_devem_funcionar()
    {
        var (usuarioA, clienteA) = await CriarUsuarioAutenticadoAsync("of_user_a");
        var (_, clienteB) = await CriarUsuarioAutenticadoAsync("of_user_b");

        // 1. Sem credencial: resumo Configurado=false e connect-token retorna 422
        var resumoInicialA = await clienteA.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoInicialA!.ServidorConfigurado.Should().BeTrue();
        resumoInicialA.Configurado.Should().BeFalse();

        var tokenSemCred = await clienteA.PostAsJsonAsync("/api/open-finance/connect-token", new ConnectTokenRequest());
        tokenSemCred.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // 2. PUT credencial inválida -> 422
        var putInvalido = await clienteA.PutAsJsonAsync(
            "/api/open-finance/credenciais",
            new SalvarCredencialPluggyRequest("cid-a", "invalido"));
        putInvalido.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // 3. PUT credencial válida -> 200 com secret mascarado (nunca o valor original)
        const string secretRealA = "pluggy_sk_segredo_valido_9876";
        var putValido = await clienteA.PutAsJsonAsync(
            "/api/open-finance/credenciais",
            new SalvarCredencialPluggyRequest("cid-a", secretRealA));
        putValido.StatusCode.Should().Be(HttpStatusCode.OK);
        var credResp = await putValido.Content.ReadFromJsonAsync<CredencialPluggyResponse>();
        credResp!.Cadastrada.Should().BeTrue();
        credResp.ClientId.Should().Be("cid-a");
        credResp.ClientSecretMascarado.Should().Be("pluggy_sk_••••••••9876");
        credResp.ClientSecretMascarado.Should().NotContain("segredo_valido");

        // Verifica que o valor salvo no banco começa com v1: e não contém o secret em texto puro
        using (var scope = _fabrica.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InvestProMaxDbContext>();
            var salva = await db.CredenciaisPluggy.FirstOrDefaultAsync(c => c.UsuarioId == usuarioA.Id);
            salva.Should().NotBeNull();
            salva!.ClientSecretCriptografado.Should().StartWith("v1:");
            salva.ClientSecretCriptografado.Should().NotContain(secretRealA);
        }

        // Usuário B continua sem credenciais
        var credB = await clienteB.GetFromJsonAsync<CredencialPluggyResponse>("/api/open-finance/credenciais");
        credB!.Cadastrada.Should().BeFalse();

        // 4. Connect token do usuário A agora funciona
        var tokenResp = await clienteA.PostAsJsonAsync("/api/open-finance/connect-token", new ConnectTokenRequest());
        tokenResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenBody = await tokenResp.Content.ReadFromJsonAsync<ConnectTokenResponse>();
        tokenBody!.AccessToken.Should().Be("fake-connect-token");

        // 5. Registrar conexão do usuário A
        var regResp = await clienteA.PostAsJsonAsync(
            "/api/open-finance/conexoes",
            new RegistrarConexaoOpenFinanceRequest("item-nubank-a", "Nubank"));
        regResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var conexaoA = await regResp.Content.ReadFromJsonAsync<ConexaoOpenFinanceResponse>();
        conexaoA!.NomeExibicao.Should().Be("Nubank");
        conexaoA.SaldoTotalEmConta.Should().Be(2500.75m);

        // 6. Resumo do usuário A mostra banco e saldos; resumo do usuário B está não configurado e vazio
        var resumoA = await clienteA.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoA!.Configurado.Should().BeTrue();
        resumoA.TotalBancosConectados.Should().Be(1);
        resumoA.TotalContasBancarias.Should().Be(1);
        resumoA.SaldoTotalConsolidado.Should().Be(2500.75m);

        var resumoB = await clienteB.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoB!.Configurado.Should().BeFalse();
        resumoB.TotalBancosConectados.Should().Be(0);
        resumoB.SaldoTotalConsolidado.Should().Be(0m);

        // 7. Usuário B não consegue editar apelido, pedir connect-token nem remover conexão do Usuário A
        var apelidoB = await clienteB.PutAsJsonAsync(
            $"/api/open-finance/conexoes/{conexaoA.Id}/apelido",
            new AtualizarApelidoConexaoRequest("Hackeado"));
        apelidoB.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var tokenItemB = await clienteB.PostAsJsonAsync(
            "/api/open-finance/connect-token",
            new ConnectTokenRequest(ItemId: conexaoA.ItemId));
        tokenItemB.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var deleteB = await clienteB.DeleteAsync($"/api/open-finance/conexoes/{conexaoA.Id}");
        deleteB.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 8. Usuário A edita apelido e depois remove suas credenciais (zera conexões locais)
        var apelidoA = await clienteA.PutAsJsonAsync(
            $"/api/open-finance/conexoes/{conexaoA.Id}/apelido",
            new AtualizarApelidoConexaoRequest("NuConta"));
        apelidoA.StatusCode.Should().Be(HttpStatusCode.OK);
        var atualizada = await apelidoA.Content.ReadFromJsonAsync<ConexaoOpenFinanceResponse>();
        atualizada!.NomeExibicao.Should().Be("NuConta");

        var delCredA = await clienteA.DeleteAsync("/api/open-finance/credenciais");
        delCredA.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var resumoPosDeleteA = await clienteA.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoPosDeleteA!.Configurado.Should().BeFalse();
        resumoPosDeleteA.TotalBancosConectados.Should().Be(0);
    }

    [Fact]
    public async Task SalvarCredencial_e_ObterResumo_sincronizam_bancos_automaticamente_via_v2_items_com_isolamento()
    {
        var (_, clienteAuto) = await CriarUsuarioAutenticadoAsync("of_user_auto");
        var (_, clienteOutro) = await CriarUsuarioAutenticadoAsync("of_user_outro");

        var putAuto = await clienteAuto.PutAsJsonAsync(
            "/api/open-finance/credenciais",
            new SalvarCredencialPluggyRequest("cid-auto", "pluggy_sk_auto_1234"));
        putAuto.StatusCode.Should().Be(HttpStatusCode.OK);

        var resumoAuto = await clienteAuto.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoAuto!.TotalBancosConectados.Should().Be(1);
        resumoAuto.Conexoes[0].ItemId.Should().Be("item-passport-inter");
        resumoAuto.SaldoTotalConsolidado.Should().Be(2500.75m);

        var resumoOutro = await clienteOutro.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoOutro!.Configurado.Should().BeFalse();
        resumoOutro.TotalBancosConectados.Should().Be(0);
    }

    private async Task<(Usuario Usuario, HttpClient Cliente)> CriarUsuarioAutenticadoAsync(string nomeUsuario)
    {
        const string senha = "Senha@Teste123";

        using var scope = _fabrica.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InvestProMaxDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var usuario = new Usuario
        {
            Nome = nomeUsuario,
            Email = $"{nomeUsuario}@teste.local",
            NomeUsuario = nomeUsuario,
            SenhaHash = hasher.Hash(senha),
            Ativo = true
        };
        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();

        var cliente = _fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var loginResponse = await cliente.PostAsJsonAsync("/api/auth/login", new LoginRequest(nomeUsuario, senha));
        loginResponse.EnsureSuccessStatusCode();

        var autenticacao = await loginResponse.Content.ReadFromJsonAsync<AutenticacaoResponse>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", autenticacao!.AccessToken);

        return (usuario, cliente);
    }

    public sealed class OpenFinanceWebFactory : CustomWebApplicationFactory
    {
        private readonly string _chaveTeste = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("OpenFinance:ChaveCriptografia", _chaveTeste);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["OpenFinance:ChaveCriptografia"] = _chaveTeste
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOpenFinanceProvider>();
                services.AddSingleton<IOpenFinanceProvider, FakeOpenFinanceProvider>();
            });
        }
    }

    private sealed class FakeOpenFinanceProvider : IOpenFinanceProvider
    {
        public Task ValidarCredenciaisAsync(PluggyCredenciais credenciais, CancellationToken ct = default)
        {
            if (string.Equals(credenciais.ClientSecret, "invalido", StringComparison.OrdinalIgnoreCase))
            {
                throw new RegraDeNegocioException("Client ID ou Client Secret inválidos na Pluggy.");
            }

            return Task.CompletedTask;
        }

        public Task<string> CriarConnectTokenAsync(
            PluggyCredenciais credenciais,
            Guid usuarioId,
            string? itemId = null,
            string? oauthRedirectUri = null,
            CancellationToken ct = default) =>
            Task.FromResult("fake-connect-token");

        public Task<IReadOnlyList<ConectorOpenFinanceDto>> ListarConectoresDisponiveisAsync(
            PluggyCredenciais credenciais,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ConectorOpenFinanceDto>>(
            [
                new ConectorOpenFinanceDto(200, "MeuPluggy", "PERSONAL_BANK", true, true, null, "ef294b", "https://meu.pluggy.ai/", "ONLINE", ["ACCOUNTS"])
            ]);

        public Task<IReadOnlyList<PluggyItemSnapshot>> ListarItensAsync(
            PluggyCredenciais credenciais,
            CancellationToken ct = default)
        {
            if (string.Equals(credenciais.ClientId, "cid-auto", StringComparison.Ordinal))
            {
                return Task.FromResult<IReadOnlyList<PluggyItemSnapshot>>(
                [
                    new PluggyItemSnapshot("item-passport-inter", 200, "MeuPluggy", null, "ef294b", "UPDATED", "SUCCESS", DateTime.UtcNow, null)
                ]);
            }

            return Task.FromResult<IReadOnlyList<PluggyItemSnapshot>>([]);
        }

        public Task<PluggyItemSnapshot?> ObterItemAsync(
            PluggyCredenciais credenciais,
            string itemId,
            CancellationToken ct = default) =>
            Task.FromResult<PluggyItemSnapshot?>(new PluggyItemSnapshot(
                itemId, 200, "MeuPluggy", null, "ef294b", "UPDATED", "SUCCESS", DateTime.UtcNow, null));

        public Task<IReadOnlyList<ContaBancariaOpenFinanceDto>> ListarContasBancariasAsync(
            PluggyCredenciais credenciais,
            string itemId,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ContaBancariaOpenFinanceDto>>(
            [
                new ContaBancariaOpenFinanceDto(
                    "acc-1", "Conta Corrente", "NuConta", "CHECKING_ACCOUNT", "1234-5", "0001/1234-5", "BRL", 2500.75m, 2500.75m, null, "Titular Teste")
            ]);

        public Task RemoverItemAsync(
            PluggyCredenciais credenciais,
            string itemId,
            CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
