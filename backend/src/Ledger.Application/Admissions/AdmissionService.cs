using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Ledger.Domain.Services;

namespace Ledger.Application.Admissions;

public sealed class AdmissionService : IAdmissionService
{
    private readonly IBranchRepository _branches;
    private readonly ICourseRepository _courses;
    private readonly IStudentRepository _students;
    private readonly IEnrollmentRepository _enrollments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public AdmissionService(
        IBranchRepository branches,
        ICourseRepository courses,
        IStudentRepository students,
        IEnrollmentRepository enrollments,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _courses = courses ?? throw new ArgumentNullException(nameof(courses));
        _students = students ?? throw new ArgumentNullException(nameof(students));
        _enrollments = enrollments ?? throw new ArgumentNullException(nameof(enrollments));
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

            var courses = new List<Course>(request.CourseIds.Count);
            foreach (var courseId in request.CourseIds)
            {
                courses.Add(await _courses.GetByIdAsync(courseId, ct)
                    ?? throw new NotFoundException("Course", courseId));
            }

            var now = _clock.UtcNow;
            var enrolledAtUtc = request.EnrolledAtUtc ?? now;

            var student = Student.Create(
                request.BranchId,
                request.FullName,
                now,
                request.StudentCode,
                request.Phone,
                request.Email);

            var enrollment = Enrollment.Create(
                student.Id,
                request.BranchId,
                enrolledAtUtc,
                request.DiscountPercent);

            foreach (var course in courses)
            {
                // Snapshots the course's current fee; rejects other-branch courses.
                enrollment.AddCourse(course);
            }

            await _students.AddAsync(student, ct);
            await _enrollments.AddAsync(enrollment, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new AdmissionResult(student, enrollment);
        }, cancellationToken);
    }

    private static void ValidateRequest(AdmitStudentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.BranchId == Guid.Empty)
        {
            errors["branchId"] = ["BranchId is required."];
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

        if (request.EnrolledAtUtc.HasValue && request.EnrolledAtUtc.Value.Offset != TimeSpan.Zero)
        {
            errors["enrolledAtUtc"] = ["EnrolledAtUtc must be in UTC (offset zero)."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }
}
