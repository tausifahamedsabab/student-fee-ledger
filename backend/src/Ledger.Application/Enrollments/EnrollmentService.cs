using Ledger.Application.Common;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Common.Models;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;
using Ledger.Domain.Services;

namespace Ledger.Application.Enrollments;

public sealed class EnrollmentService : IEnrollmentService
{
    private readonly IEnrollmentRepository _enrollments;
    private readonly IStudentRepository _students;
    private readonly IBranchRepository _branches;
    private readonly ICourseRepository _courses;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public EnrollmentService(
        IEnrollmentRepository enrollments,
        IStudentRepository students,
        IBranchRepository branches,
        ICourseRepository courses,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _enrollments = enrollments ?? throw new ArgumentNullException(nameof(enrollments));
        _students = students ?? throw new ArgumentNullException(nameof(students));
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _courses = courses ?? throw new ArgumentNullException(nameof(courses));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public Task<Enrollment> CreateAsync(CreateEnrollmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);

        return _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var student = await _students.GetByIdAsync(request.StudentId, ct)
                ?? throw new NotFoundException("Student", request.StudentId);

            if (await _branches.GetByIdAsync(request.BranchId, ct) is null)
            {
                throw new NotFoundException("Branch", request.BranchId);
            }

            if (student.BranchId != request.BranchId)
            {
                throw new DomainException("The student does not belong to the specified branch.");
            }

            var enrollment = Enrollment.Create(
                request.StudentId,
                request.BranchId,
                request.EnrolledAtUtc ?? _clock.UtcNow,
                request.DiscountPercent);

            foreach (var courseId in request.CourseIds)
            {
                var course = await _courses.GetByIdAsync(courseId, ct)
                    ?? throw new NotFoundException("Course", courseId);
                enrollment.AddCourse(course);
            }

            await _enrollments.AddAsync(enrollment, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return enrollment;
        }, cancellationToken);
    }

    public async Task<Enrollment> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw ValidationException.Single("id", "A non-empty enrollment id is required.");
        }

        return await _enrollments.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Enrollment", id);
    }

    public async Task<PagedResult<Enrollment>> ListAsync(
        Guid? studentId = null,
        Guid? branchId = null,
        EnrollmentStatus? status = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _enrollments.ListAsync(studentId, branchId, status, paging.Skip, paging.Take, cancellationToken);
        return new PagedResult<Enrollment>(items, totalCount, paging.Page, paging.PageSize);
    }

    public async Task<EnrollmentCourse> AddCourseAsync(Guid enrollmentId, Guid courseId, CancellationToken cancellationToken = default)
    {
        if (courseId == Guid.Empty)
        {
            throw ValidationException.Single("courseId", "CourseId is required.");
        }

        var enrollment = await GetAsync(enrollmentId, cancellationToken);
        var course = await _courses.GetByIdAsync(courseId, cancellationToken)
            ?? throw new NotFoundException("Course", courseId);

        var enrollmentCourse = enrollment.AddCourse(course);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return enrollmentCourse;
    }

    public async Task<Enrollment> CancelAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var enrollment = await GetAsync(enrollmentId, cancellationToken);
        enrollment.Cancel(_clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return enrollment;
    }

    private static void ValidateRequest(CreateEnrollmentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.StudentId == Guid.Empty)
        {
            errors["studentId"] = ["StudentId is required."];
        }

        if (request.BranchId == Guid.Empty)
        {
            errors["branchId"] = ["BranchId is required."];
        }

        if (request.CourseIds is null || request.CourseIds.Count == 0)
        {
            errors["courseIds"] = ["At least one course is required."];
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
