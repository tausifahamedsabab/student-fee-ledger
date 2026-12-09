using FluentValidation;

namespace Ledger.Application.Courses;

public sealed class CreateCourseRequestValidator : AbstractValidator<CreateCourseRequest>
{
    public CreateCourseRequestValidator()
    {
        RuleFor(x => x.ProgramId)
            .NotEmpty().WithMessage("ProgramId is required.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Course name is required.")
            .MaximumLength(200);

        RuleFor(x => x.FeeAmount)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Course fee must not be negative.");
    }
}

public sealed class UpdateCourseFeeRequestValidator : AbstractValidator<UpdateCourseFeeRequest>
{
    public UpdateCourseFeeRequestValidator()
    {
        RuleFor(x => x.FeeAmount)
            .GreaterThan(0)
            .WithMessage("Fee must be a positive whole number.");
    }
}
