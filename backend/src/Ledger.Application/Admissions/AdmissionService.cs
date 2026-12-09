using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Ledger.Domain.Services;

namespace Ledger.Application.Admissions;

public sealed class AdmissionService : IAdmissionService
{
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
            if (await _branches.GetByIdAsync(request.BranchId, ct) is null)
            {
                throw new NotFoundException("Branch", request.BranchId);
            }

            if (await _programs.GetByIdAsync(request.ProgramId, ct) is null)
            {
                throw new NotFoundException("Program", request.ProgramId);
            }

            var courses = new List<Course>(request.CourseIds.Count);
            foreach (var courseId in request.CourseIds)
            {
                courses.Add(await _courses.GetByIdAsync(courseId, ct)
                    ?? throw new NotFoundException("Course", courseId));
            }

            // Snapshots course name/fee + per-course discount/payable; totals
            // are derived from the lines (domain rule, AwayFromZero rounding).
            var student = Student.Admit(
                request.BranchId,
                request.ProgramId,
                request.Name,
                request.Mobile,
                request.DiscountPercent,
                courses,
                _clock.UtcNow);

            await _students.AddAsync(student, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new AdmissionResult(student);
        }, cancellationToken);
    }

    private static void ValidateRequest(AdmitStudentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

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

        if (request.DiscountPercent < FeeCalculator.MinDiscountPercent
            || request.DiscountPercent > FeeCalculator.MaxDiscountPercent)
        {
            errors["discountPercent"] = ["Discount percent must be between 0 and 100."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }
}
