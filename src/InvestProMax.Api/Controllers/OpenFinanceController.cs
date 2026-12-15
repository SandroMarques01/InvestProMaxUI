using FluentValidation;
using InvestProMax.Application.OpenFinance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvestProMax.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/open-finance")]
public class OpenFinanceController : ControllerBase
{
    private readonly IOpenFinanceService _service;
    private readonly IValidator<RegistrarConexaoOpenFinanceRequest> _registrarValidator;
    private readonly IValidator<AtualizarApelidoConexaoRequest> _apelidoValidator;
    private readonly IValidator<SalvarCredencialPluggyRequest> _credencialValidator;

    public OpenFinanceController(
        IOpenFinanceService service,
        IValidator<RegistrarConexaoOpenFinanceRequest> registrarValidator,
        IValidator<AtualizarApelidoConexaoRequest> apelidoValidator,
        IValidator<SalvarCredencialPluggyRequest> credencialValidator)
    {
        _service = service;
        _registrarValidator = registrarValidator;
        _apelidoValidator = apelidoValidator;
        _credencialValidator = credencialValidator;
    }

    [HttpGet("resumo")]
    public async Task<ActionResult<ResumoOpenFinanceResponse>> ObterResumo(CancellationToken ct) =>
        Ok(await _service.ObterResumoAsync(ct));

    [HttpGet("credenciais")]
    public async Task<ActionResult<CredencialPluggyResponse>> ObterCredenciais(CancellationToken ct) =>
        Ok(await _service.ObterCredencialAsync(ct));

    [HttpPut("credenciais")]
    public async Task<ActionResult<CredencialPluggyResponse>> SalvarCredenciais(
        [FromBody] SalvarCredencialPluggyRequest request,
        CancellationToken ct)
    {
        await _credencialValidator.ValidateAndThrowAsync(request, ct);
        return Ok(await _service.SalvarCredencialAsync(request, ct));
    }

    [HttpDelete("credenciais")]
    public async Task<IActionResult> RemoverCredenciais(CancellationToken ct)
    {
        await _service.RemoverCredencialAsync(ct);
        return NoContent();
    }

    [HttpPost("connect-token")]
    public async Task<ActionResult<ConnectTokenResponse>> CriarConnectToken(
        [FromBody] ConnectTokenRequest? request,
        CancellationToken ct) =>
        Ok(await _service.CriarConnectTokenAsync(request ?? new ConnectTokenRequest(), ct));

    [HttpPost("conexoes")]
    public async Task<ActionResult<ConexaoOpenFinanceResponse>> RegistrarConexao(
        [FromBody] RegistrarConexaoOpenFinanceRequest request,
        CancellationToken ct)
    {
        await _registrarValidator.ValidateAndThrowAsync(request, ct);
        return Ok(await _service.RegistrarConexaoAsync(request, ct));
    }

    [HttpPut("conexoes/{id:guid}/apelido")]
    public async Task<ActionResult<ConexaoOpenFinanceResponse>> AtualizarApelido(
        Guid id,
        [FromBody] AtualizarApelidoConexaoRequest request,
        CancellationToken ct)
    {
        await _apelidoValidator.ValidateAndThrowAsync(request, ct);
        return Ok(await _service.AtualizarApelidoAsync(id, request, ct));
    }

    [HttpDelete("conexoes/{id:guid}")]
    public async Task<IActionResult> RemoverConexao(
        Guid id,
        [FromQuery] bool revogarNaPluggy = false,
        CancellationToken ct = default)
    {
        await _service.RemoverConexaoAsync(id, revogarNaPluggy, ct);
        return NoContent();
    }
}
