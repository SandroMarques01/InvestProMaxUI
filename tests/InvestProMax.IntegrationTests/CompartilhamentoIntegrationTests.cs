using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using InvestProMax.Application.Auth;
using InvestProMax.Application.Common;
using InvestProMax.Application.Compartilhamento;
using InvestProMax.Application.Dashboard;
using InvestProMax.Application.OpenFinance;
using InvestProMax.Application.Papeis;
using InvestProMax.Domain.Enums;
using Xunit;

namespace InvestProMax.IntegrationTests;

public class CompartilhamentoIntegrationTests : IsolamentoTestBase
{
    public CompartilhamentoIntegrationTests(CustomWebApplicationFactory fabrica) : base(fabrica) { }

    [Fact]
    public async Task Compartilhamento_entre_usuarios_deve_respeitar_modulos_permissoes_e_revogacao()
    {
        var (sandro, clienteSandro) = await CriarUsuarioAutenticadoAsync("sandro_share");
        var (esposa, clienteEsposa) = await CriarUsuarioAutenticadoAsync("esposa_share");

        // 1. Sandro cria um papel na própria carteira
        var criarItausa = await clienteSandro.PostAsJsonAsync(
            "/api/papeis",
            new CriarPapelRequest("ITSA4", "Itaúsa", TipoPapel.Acao, 10.50m, "Carteira do Sandro", null));
        criarItausa.StatusCode.Should().Be(HttpStatusCode.Created);

        // 2. Sandro compartilha apenas Investimentos em modo SomenteLeitura com a esposa (usando e-mail)
        var criarShareResp = await clienteSandro.PostAsJsonAsync(
            "/api/compartilhamentos",
            new CriarCompartilhamentoRequest(
                esposa.Email,
                NivelPermissaoCompartilhamento.SomenteLeitura,
                PermiteInvestimentos: true,
                PermiteContasAPagar: false,
                PermiteOpenFinance: false));
        criarShareResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var shareCriado = await criarShareResp.Content.ReadFromJsonAsync<CompartilhamentoConcedidoDto>();
        shareCriado.Should().NotBeNull();
        shareCriado!.ConvidadoUsuarioId.Should().Be(esposa.Id);

        // 3. Esposa consulta resumo de compartilhamentos e recebe a carteira de Sandro
        var resumoEsposa = await clienteEsposa.GetFromJsonAsync<ResumoCompartilhamentosResponse>("/api/compartilhamentos/resumo");
        resumoEsposa!.Recebidos.Should().ContainSingle(r => r.TitularUsuarioId == sandro.Id);

        // 4. Sem header, esposa não vê o papel do Sandro
        var papeisPropriosEsposa = await clienteEsposa.GetFromJsonAsync<PaginaResultado<PapelResponse>>("/api/papeis");
        papeisPropriosEsposa!.Itens.Should().BeEmpty();

        // 5. Com header X-Carteira-Usuario-Id, esposa visualiza Investimentos de Sandro em SomenteLeitura
        clienteEsposa.DefaultRequestHeaders.Add("X-Carteira-Usuario-Id", sandro.Id.ToString("D"));

        var papeisCompartilhados = await clienteEsposa.GetFromJsonAsync<PaginaResultado<PapelResponse>>("/api/papeis");
        papeisCompartilhados!.Itens.Should().ContainSingle(p => p.Codigo == "ITSA4");

        var dashboardResp = await clienteEsposa.GetAsync("/api/dashboard");
        dashboardResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var dashboard = await dashboardResp.Content.ReadFromJsonAsync<DashboardResponse>();
        dashboard.Should().NotBeNull();

        // Rota pessoal (/api/auth/minha-conta) ignora header e retorna a própria esposa
        var minhaConta = await clienteEsposa.GetFromJsonAsync<UsuarioResponse>("/api/auth/minha-conta");
        minhaConta!.Id.Should().Be(esposa.Id);

        // Escrita em SomenteLeitura -> 403 Forbidden
        var escritaBloqueada = await clienteEsposa.PostAsJsonAsync(
            "/api/papeis",
            new CriarPapelRequest("PETR4", "Petrobras", TipoPapel.Acao, 38.00m, null, null));
        escritaBloqueada.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Módulos não liberados -> 403 Forbidden
        (await clienteEsposa.GetAsync("/api/contas")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await clienteEsposa.GetAsync("/api/open-finance/resumo")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 6. Sandro altera para LeituraEEscrita e habilita OpenFinance
        var editarShareResp = await clienteSandro.PutAsJsonAsync(
            $"/api/compartilhamentos/{shareCriado.Id}",
            new AtualizarCompartilhamentoRequest(
                NivelPermissaoCompartilhamento.LeituraEEscrita,
                PermiteInvestimentos: true,
                PermiteContasAPagar: false,
                PermiteOpenFinance: true));
        editarShareResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Agora esposa consegue criar papel na carteira do Sandro
        var escritaLiberada = await clienteEsposa.PostAsJsonAsync(
            "/api/papeis",
            new CriarPapelRequest("BBAS3", "Banco do Brasil", TipoPapel.Acao, 26.00m, null, null));
        escritaLiberada.StatusCode.Should().Be(HttpStatusCode.Created);

        // Papel aparece na carteira do Sandro, mas não na carteira pessoal da esposa
        var papeisSandro = await clienteSandro.GetFromJsonAsync<PaginaResultado<PapelResponse>>("/api/papeis");
        papeisSandro!.Itens.Should().Contain(p => p.Codigo == "BBAS3");

        clienteEsposa.DefaultRequestHeaders.Remove("X-Carteira-Usuario-Id");
        var papeisEsposaApos = await clienteEsposa.GetFromJsonAsync<PaginaResultado<PapelResponse>>("/api/papeis");
        papeisEsposaApos!.Itens.Should().NotContain(p => p.Codigo == "BBAS3");

        clienteEsposa.DefaultRequestHeaders.Add("X-Carteira-Usuario-Id", sandro.Id.ToString("D"));

        // Open Finance liberado para resumo, mas credenciais e configuracao continuam bloqueadas
        var ofResumoResp = await clienteEsposa.GetAsync("/api/open-finance/resumo");
        ofResumoResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var ofResumo = await ofResumoResp.Content.ReadFromJsonAsync<ResumoOpenFinanceResponse>();
        ofResumo!.Credencial.Should().BeNull();

        (await clienteEsposa.GetAsync("/api/open-finance/credenciais")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await clienteEsposa.DeleteAsync("/api/configuracao/zerar-base")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 7. Sandro revoga o compartilhamento -> acesso bloqueado imediatamente
        var revogarResp = await clienteSandro.DeleteAsync($"/api/compartilhamentos/{shareCriado.Id}");
        revogarResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await clienteEsposa.GetAsync("/api/dashboard")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
