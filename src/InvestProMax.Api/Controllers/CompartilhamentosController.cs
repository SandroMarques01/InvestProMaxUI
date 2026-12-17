using FluentValidation;
using InvestProMax.Application.Compartilhamento;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvestProMax.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/compartilhamentos")]
public class CompartilhamentosController : ControllerBase
{
    private readonly ICompartilhamentoService _service;
    private readonly IValidator<CriarCompartilhamentoRequest> _criarValidator;
    private readonly IValidator<AtualizarCompartilhamentoRequest> _atualizarValidator;

    public CompartilhamentosController(
        ICompartilhamentoService service,
        IValidator<CriarCompartilhamentoRequest> criarValidator,
        IValidator<AtualizarCompartilhamentoRequest> atualizarValidator)
    {
        _service = service;
        _criarValidator = criarValidator;
        _atualizarValidator = atualizarValidator;
    }

    [HttpGet("resumo")]
    public async Task<ActionResult<ResumoCompartilhamentosResponse>> ObterResumo(CancellationToken ct) =>
        Ok(await _service.ObterResumoAsync(ct));

    [HttpPost]
    public async Task<ActionResult<CompartilhamentoConcedidoDto>> Criar(
        [FromBody] CriarCompartilhamentoRequest request,
        CancellationToken ct)
    {
        await _criarValidator.ValidateAndThrowAsync(request, ct);
        var criado = await _service.CriarAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, criado);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CompartilhamentoConcedidoDto>> Atualizar(
        Guid id,
        [FromBody] AtualizarCompartilhamentoRequest request,
        CancellationToken ct)
    {
        await _atualizarValidator.ValidateAndThrowAsync(request, ct);
        return Ok(await _service.AtualizarAsync(id, request, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Remover(Guid id, CancellationToken ct)
    {
        await _service.RemoverAsync(id, ct);
        return NoContent();
    }
}
