using FluentValidation;

namespace Ledger.Application.Programs;

public sealed class CreateProgramRequestValidator : AbstractValidator<CreateProgramRequest>
{
    public CreateProgramRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Program name is required.")
            .MaximumLength(200);

        RuleFor(x => x.Courses)
            .NotNull().WithMessage("At least one course is required.")
            .Must(courses => courses.Count >= 1)
            .WithMessage("At least one course is required.");

        RuleForEach(x => x.Courses).ChildRules(course =>
        {
            course.RuleFor(c => c.Name)
                .NotEmpty().WithMessage("Course name is required.")
                .MaximumLength(200);

            course.RuleFor(c => c.FeeAmount)
                .GreaterThan(0)
                .WithMessage("Course fee must be a positive whole number.");
        });
    }
}
