using FluentValidation;

namespace InvestProMax.Application.OpenFinance;

public sealed class RegistrarConexaoOpenFinanceValidator : AbstractValidator<RegistrarConexaoOpenFinanceRequest>
{
    public RegistrarConexaoOpenFinanceValidator()
    {
        RuleFor(x => x.ItemId)
            .NotEmpty().WithMessage("O identificador do item (ItemId) é obrigatório.")
            .MaximumLength(100).WithMessage("O ItemId não pode exceder 100 caracteres.");

        RuleFor(x => x.ApelidoInstituicao)
            .MaximumLength(120).WithMessage("O apelido do banco não pode exceder 120 caracteres.");
    }
}

public sealed class AtualizarApelidoConexaoValidator : AbstractValidator<AtualizarApelidoConexaoRequest>
{
    public AtualizarApelidoConexaoValidator()
    {
        RuleFor(x => x.ApelidoInstituicao)
            .MaximumLength(120).WithMessage("O apelido do banco não pode exceder 120 caracteres.");
    }
}
