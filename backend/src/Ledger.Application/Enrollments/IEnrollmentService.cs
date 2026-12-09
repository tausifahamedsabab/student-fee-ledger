using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.Application.Enrollments;

public sealed record CreateEnrollmentRequest(
    Guid StudentId,
    Guid BranchId,
    IReadOnlyList<Guid> CourseIds,
    decimal DiscountPercent = 0m,
    DateTimeOffset? EnrolledAtUtc = null);

public interface IEnrollmentService
{
    Task<Enrollment> CreateAsync(CreateEnrollmentRequest request, CancellationToken cancellationToken = default);

    Task<Enrollment> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PagedResult<Enrollment>> ListAsync(
        Guid? studentId = null,
        Guid? branchId = null,
        EnrollmentStatus? status = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    /// <summary>Adds a course (snapshotting its current fee) to an active enrollment.</summary>
    Task<EnrollmentCourse> AddCourseAsync(Guid enrollmentId, Guid courseId, CancellationToken cancellationToken = default);

    Task<Enrollment> CancelAsync(Guid enrollmentId, CancellationToken cancellationToken = default);
}
