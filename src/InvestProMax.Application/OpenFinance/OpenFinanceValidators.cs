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

public sealed class SalvarCredencialPluggyValidator : AbstractValidator<SalvarCredencialPluggyRequest>
{
    public SalvarCredencialPluggyValidator()
    {
        RuleFor(x => x.ClientId)
            .NotEmpty().WithMessage("O Client ID da Pluggy é obrigatório.")
            .MaximumLength(100).WithMessage("O Client ID não pode exceder 100 caracteres.");

        RuleFor(x => x.ClientSecret)
            .NotEmpty().WithMessage("O Client Secret da Pluggy é obrigatório.")
            .MaximumLength(200).WithMessage("O Client Secret não pode exceder 200 caracteres.");
    }
}
