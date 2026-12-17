using FluentValidation;

namespace InvestProMax.Application.Compartilhamento;

public sealed class CriarCompartilhamentoRequestValidator : AbstractValidator<CriarCompartilhamentoRequest>
{
    public CriarCompartilhamentoRequestValidator()
    {
        RuleFor(x => x.IdentificadorUsuario)
            .NotEmpty().WithMessage("Informe o e-mail ou login do usuário com quem deseja compartilhar.")
            .MinimumLength(3).WithMessage("O e-mail ou login deve ter pelo menos 3 caracteres.")
            .MaximumLength(255).WithMessage("O identificador não pode exceder 255 caracteres.");

        RuleFor(x => x.NivelPermissao)
            .IsInEnum().WithMessage("Nível de permissão inválido.");

        RuleFor(x => x)
            .Must(x => x.PermiteInvestimentos || x.PermiteContasAPagar || x.PermiteOpenFinance)
            .WithMessage("Selecione pelo menos um módulo para compartilhar (Investimentos, Contas a pagar ou Open Finance).");
    }
}

public sealed class AtualizarCompartilhamentoRequestValidator : AbstractValidator<AtualizarCompartilhamentoRequest>
{
    public AtualizarCompartilhamentoRequestValidator()
    {
        RuleFor(x => x.NivelPermissao)
            .IsInEnum().WithMessage("Nível de permissão inválido.");

        RuleFor(x => x)
            .Must(x => x.PermiteInvestimentos || x.PermiteContasAPagar || x.PermiteOpenFinance)
            .WithMessage("Selecione pelo menos um módulo para manter o compartilhamento ativo.");
    }
}
