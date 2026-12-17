using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using InvestProMax.Api.Auth;
using InvestProMax.Application.Compartilhamento;
using InvestProMax.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace InvestProMax.Api.Middleware;

/// <summary>
/// Valida o header opcional <c>X-Carteira-Usuario-Id</c> para alternância para uma carteira
/// compartilhada por outro usuário. Aplica política fail-closed por módulo e permissão.
/// </summary>
public sealed class CarteiraCompartilhadaMiddleware
{
    private readonly RequestDelegate _next;

    public CarteiraCompartilhadaMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(
        HttpContext context,
        ICompartilhamentoCarteiraRepository compartilhamentoRepository)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue(CarteiraCompartilhadaConstantes.HeaderNome, out var valores)
            || string.IsNullOrWhiteSpace(valores.ToString()))
        {
            await _next(context);
            return;
        }

        var headerBruto = valores.FirstOrDefault()?.Trim();
        if (!Guid.TryParse(headerBruto, out var titularId) || titularId == Guid.Empty)
        {
            await EscreverErroAsync(
                context,
                HttpStatusCode.BadRequest,
                "O identificador da carteira selecionada (X-Carteira-Usuario-Id) é inválido.");
            return;
        }

        var usuarioAuthClaim = context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!Guid.TryParse(usuarioAuthClaim, out var usuarioAutenticadoId))
        {
            await _next(context);
            return;
        }

        if (titularId == usuarioAutenticadoId)
        {
            await _next(context);
            return;
        }

        var path = context.Request.Path;

        // Rotas pessoais/administrativas operam sempre no usuário autenticado e ignoram a troca de contexto.
        if (path.StartsWithSegments("/api/auth", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/compartilhamentos", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/dashboard/layout", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/configuracao/info-ambiente", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var compartilhamento = await compartilhamentoRepository.ObterAtivoPorParAsync(
            titularId,
            usuarioAutenticadoId,
            context.RequestAborted);

        if (compartilhamento is null)
        {
            await EscreverErroAsync(
                context,
                HttpStatusCode.Forbidden,
                "Você não tem acesso a esta carteira compartilhada ou o compartilhamento foi revogado.");
            return;
        }

        if (path.StartsWithSegments("/api/open-finance/credenciais", StringComparison.OrdinalIgnoreCase))
        {
            await EscreverErroAsync(
                context,
                HttpStatusCode.Forbidden,
                "As credenciais da Pluggy só podem ser visualizadas ou alteradas pelo titular da conta.");
            return;
        }

        if (path.StartsWithSegments("/api/configuracao", StringComparison.OrdinalIgnoreCase))
        {
            await EscreverErroAsync(
                context,
                HttpStatusCode.Forbidden,
                "Importações, backups e limpeza de dados só podem ser executados na sua própria carteira.");
            return;
        }

        var moduloPermitido = VerificarModuloPermitido(path, compartilhamento);
        if (moduloPermitido is null)
        {
            await EscreverErroAsync(
                context,
                HttpStatusCode.Forbidden,
                "Esta funcionalidade não está disponível em carteiras compartilhadas.");
            return;
        }

        if (!moduloPermitido.Value)
        {
            await EscreverErroAsync(
                context,
                HttpStatusCode.Forbidden,
                "Este módulo não foi liberado neste compartilhamento.");
            return;
        }

        var ehLeitura = HttpMethods.IsGet(context.Request.Method)
            || HttpMethods.IsHead(context.Request.Method)
            || HttpMethods.IsOptions(context.Request.Method);

        if (!ehLeitura && compartilhamento.NivelPermissao != NivelPermissaoCompartilhamento.LeituraEEscrita)
        {
            await EscreverErroAsync(
                context,
                HttpStatusCode.Forbidden,
                "Esta carteira foi compartilhada com você em modo somente leitura.");
            return;
        }

        context.Items[CarteiraCompartilhadaConstantes.ItemUsuarioEfetivo] = titularId;
        await _next(context);
    }

    private static bool? VerificarModuloPermitido(PathString path, Domain.Entidades.CompartilhamentoCarteira c)
    {
        if (path.StartsWithSegments("/api/dashboard", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/papeis", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/transacoes", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/dividendos", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/ativos", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/inventario", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/segmentos", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/cotacoes", StringComparison.OrdinalIgnoreCase))
        {
            return c.PermiteInvestimentos;
        }

        if (path.StartsWithSegments("/api/contas", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/faturas", StringComparison.OrdinalIgnoreCase))
        {
            return c.PermiteContasAPagar;
        }

        if (path.StartsWithSegments("/api/open-finance", StringComparison.OrdinalIgnoreCase))
        {
            return c.PermiteOpenFinance;
        }

        return null;
    }

    private static async Task EscreverErroAsync(HttpContext context, HttpStatusCode status, string titulo)
    {
        var problemDetails = new ProblemDetails
        {
            Status = (int)status,
            Title = titulo,
            Instance = context.Request.Path
        };

        context.Response.StatusCode = (int)status;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails, options: null, contentType: "application/problem+json");
    }
}
