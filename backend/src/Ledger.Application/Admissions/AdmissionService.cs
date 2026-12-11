using System.Text.RegularExpressions;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Fees;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using DomainFeeCalculator = Ledger.Domain.Services.FeeCalculator;

namespace Ledger.Application.Admissions;

public sealed class AdmissionService : IAdmissionService
{
    // Bangladesh mobile: 11 digits, starts with 01, operator digit 3-9.
    private static readonly Regex BangladeshMobilePattern =
        new("^01[3-9][0-9]{8}$", RegexOptions.Compiled);

    private readonly IBranchRepository _branches;
    private readonly IProgramRepository _programs;
    private readonly ICourseRepository _courses;
    private readonly IStudentRepository _students;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public AdmissionService(
        IBranchRepository branches,
        IProgramRepository programs,
        ICourseRepository courses,
        IStudentRepository students,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _programs = programs ?? throw new ArgumentNullException(nameof(programs));
        _courses = courses ?? throw new ArgumentNullException(nameof(courses));
        _students = students ?? throw new ArgumentNullException(nameof(students));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public Task<AdmissionResult> AdmitAsync(AdmitStudentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);

        return _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var branch = await _branches.GetByIdAsync(request.BranchId, ct)
                ?? throw new NotFoundException("Branch", request.BranchId);

            var program = await _programs.GetByIdAsync(request.ProgramId, ct)
                ?? throw new NotFoundException("Program", request.ProgramId);

            if (!program.IsActive)
            {
                throw ValidationException.Single(
                    "programId", "Program is archived and cannot accept new admissions.");
            }

            var courses = new List<Course>(request.CourseIds.Count);
            foreach (var courseId in request.CourseIds)
            {
                courses.Add(await _courses.GetByIdAsync(courseId, ct)
                    ?? throw new NotFoundException("Course", courseId));
            }

            // Pure calculation (also validates positive fees): totals and the
            // proportional allocation the snapshots must reproduce exactly.
            FeeCalculation calculation;
            try
            {
                calculation = FeeCalculator.Calculate(
                    courses.Select(c => new CourseFeeInput(c.Id, c.Name, c.FeeAmount)).ToList(),
                    request.DiscountPercent);
            }
            catch (ArgumentException ex)
            {
                throw ValidationException.Single("courseIds", ex.Message);
            }

            // Domain factory snapshots names/fees and applies the same
            // largest-remainder allocation; totals must agree exactly.
            var student = Student.Admit(
                request.BranchId,
                request.ProgramId,
                request.Name,
                request.Mobile,
                request.DiscountPercent,
                courses,
                _clock.UtcNow);

            if (student.TotalFee != calculation.TotalFee
                || student.TotalDiscount != calculation.TotalDiscount
                || student.TotalPayable != calculation.TotalPayable)
            {
                throw new InvalidOperationException("Fee calculation does not match admission snapshots.");
            }

            await _students.AddAsync(student, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new AdmissionResult(student, branch, program);
        }, cancellationToken);
    }

    private static void ValidateRequest(AdmitStudentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            errors["name"] = ["Student name is required."];
        }

        if (!BangladeshMobilePattern.IsMatch(request.Mobile?.Trim() ?? string.Empty))
        {
            errors["mobile"] = ["Mobile must be a Bangladesh 11-digit number starting with 01."];
        }

        if (request.BranchId == Guid.Empty)
        {
            errors["branchId"] = ["BranchId is required."];
        }

        if (request.ProgramId == Guid.Empty)
        {
            errors["programId"] = ["ProgramId is required."];
        }

        if (request.CourseIds is null || request.CourseIds.Count == 0)
        {
            errors["courseIds"] = ["At least one course is required for admission."];
        }
        else if (request.CourseIds.Distinct().Count() != request.CourseIds.Count)
        {
            errors["courseIds"] = ["CourseIds must not contain duplicates."];
        }

        if (request.DiscountPercent < DomainFeeCalculator.MinDiscountPercent
            || request.DiscountPercent > DomainFeeCalculator.MaxDiscountPercent)
        {
            errors["discountPercent"] = ["Discount percent must be between 0 and 100."];
        }
        else if (request.DiscountPercent * 100m != decimal.Truncate(request.DiscountPercent * 100m))
        {
            errors["discountPercent"] = ["Discount percent must have at most 2 decimal places."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }
}
