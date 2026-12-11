using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using InvestProMax.Application.Auth;
using InvestProMax.Application.Common.Interfaces;
using InvestProMax.Application.OpenFinance;
using InvestProMax.Domain.Entidades;
using InvestProMax.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace InvestProMax.IntegrationTests;

public class OpenFinanceIntegrationTests : IClassFixture<OpenFinanceIntegrationTests.OpenFinanceWebFactory>
{
    private readonly OpenFinanceWebFactory _fabrica;

    public OpenFinanceIntegrationTests(OpenFinanceWebFactory fabrica) => _fabrica = fabrica;

    [Fact]
    public async Task Fluxo_completo_e_isolamento_por_usuario_devem_funcionar()
    {
        var (_, clienteA) = await CriarUsuarioAutenticadoAsync("of_user_a");
        var (_, clienteB) = await CriarUsuarioAutenticadoAsync("of_user_b");

        // 1. Connect token
        var tokenResp = await clienteA.PostAsJsonAsync("/api/open-finance/connect-token", new ConnectTokenRequest());
        tokenResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenBody = await tokenResp.Content.ReadFromJsonAsync<ConnectTokenResponse>();
        tokenBody!.AccessToken.Should().Be("fake-connect-token");

        // 2. Registrar conexão do usuário A
        var regResp = await clienteA.PostAsJsonAsync(
            "/api/open-finance/conexoes",
            new RegistrarConexaoOpenFinanceRequest("item-nubank-a", "Nubank"));
        regResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var conexaoA = await regResp.Content.ReadFromJsonAsync<ConexaoOpenFinanceResponse>();
        conexaoA!.NomeExibicao.Should().Be("Nubank");
        conexaoA.SaldoTotalEmConta.Should().Be(2500.75m);

        // 3. Resumo do usuário A mostra banco e saldos; resumo do usuário B está vazio
        var resumoA = await clienteA.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoA!.Configurado.Should().BeTrue();
        resumoA.TotalBancosConectados.Should().Be(1);
        resumoA.TotalContasBancarias.Should().Be(1);
        resumoA.SaldoTotalConsolidado.Should().Be(2500.75m);

        var resumoB = await clienteB.GetFromJsonAsync<ResumoOpenFinanceResponse>("/api/open-finance/resumo");
        resumoB!.TotalBancosConectados.Should().Be(0);
        resumoB.SaldoTotalConsolidado.Should().Be(0m);

        // 4. Usuário B não consegue editar apelido, pedir connect-token nem remover conexão do Usuário A
        var apelidoB = await clienteB.PutAsJsonAsync(
            $"/api/open-finance/conexoes/{conexaoA.Id}/apelido",
            new AtualizarApelidoConexaoRequest("Hackeado"));
        apelidoB.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var tokenItemB = await clienteB.PostAsJsonAsync(
            "/api/open-finance/connect-token",
            new ConnectTokenRequest(ItemId: conexaoA.ItemId));
        tokenItemB.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var deleteB = await clienteB.DeleteAsync($"/api/open-finance/conexoes/{conexaoA.Id}");
        deleteB.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 5. Usuário A edita apelido e remove sua conexão
        var apelidoA = await clienteA.PutAsJsonAsync(
            $"/api/open-finance/conexoes/{conexaoA.Id}/apelido",
            new AtualizarApelidoConexaoRequest("NuConta"));
        apelidoA.StatusCode.Should().Be(HttpStatusCode.OK);
        var atualizada = await apelidoA.Content.ReadFromJsonAsync<ConexaoOpenFinanceResponse>();
        atualizada!.NomeExibicao.Should().Be("NuConta");

        var deleteA = await clienteA.DeleteAsync($"/api/open-finance/conexoes/{conexaoA.Id}?revogarNaPluggy=false");
        deleteA.StatusCode.Should().Be(HttpStatusCode.NoContent);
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
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOpenFinanceProvider>();
                services.AddSingleton<IOpenFinanceProvider, FakeOpenFinanceProvider>();
            });
        }
    }

    private sealed class FakeOpenFinanceProvider : IOpenFinanceProvider
    {
        public bool EstaConfigurado => true;

        public Task<string> CriarConnectTokenAsync(
            Guid usuarioId,
            string? itemId = null,
            string? oauthRedirectUri = null,
            CancellationToken ct = default) =>
            Task.FromResult("fake-connect-token");

        public Task<IReadOnlyList<ConectorOpenFinanceDto>> ListarConectoresDisponiveisAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ConectorOpenFinanceDto>>(
            [
                new ConectorOpenFinanceDto(200, "MeuPluggy", "PERSONAL_BANK", true, true, null, "ef294b", "https://meu.pluggy.ai/", "ONLINE", ["ACCOUNTS"])
            ]);

        public Task<PluggyItemSnapshot?> ObterItemAsync(string itemId, CancellationToken ct = default) =>
            Task.FromResult<PluggyItemSnapshot?>(new PluggyItemSnapshot(
                itemId, 200, "MeuPluggy", null, "ef294b", "UPDATED", "SUCCESS", DateTime.UtcNow, null));

        public Task<IReadOnlyList<ContaBancariaOpenFinanceDto>> ListarContasBancariasAsync(string itemId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ContaBancariaOpenFinanceDto>>(
            [
                new ContaBancariaOpenFinanceDto(
                    "acc-1", "Conta Corrente", "NuConta", "CHECKING_ACCOUNT", "1234-5", "0001/1234-5", "BRL", 2500.75m, 2500.75m, null, "Titular Teste")
            ]);

        public Task RemoverItemAsync(string itemId, CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
