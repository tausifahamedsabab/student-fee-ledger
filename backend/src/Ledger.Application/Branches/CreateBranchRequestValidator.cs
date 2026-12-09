using FluentValidation;

namespace Ledger.Application.Branches;

public sealed class CreateBranchRequestValidator : AbstractValidator<CreateBranchRequest>
{
    public CreateBranchRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Branch name is required.")
            .MaximumLength(200);

        RuleFor(x => x.Code)
            .Matches("^[0-9]{3}$")
            .WithMessage("Code must be exactly 3 numeric digits.");
    }
}
