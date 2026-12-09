using Ledger.Domain.Entities;

namespace Ledger.Application.Admissions;

public sealed record AdmitStudentRequest(
    Guid BranchId,
    string FullName,
    IReadOnlyList<Guid> CourseIds,
    decimal DiscountPercent = 0m,
    string? StudentCode = null,
    string? Phone = null,
    string? Email = null,
    DateTimeOffset? EnrolledAtUtc = null);

public sealed record AdmissionResult(Student Student, Enrollment Enrollment);

public interface IAdmissionService
{
    /// <summary>
    /// Admits a student: creates the student and their first enrollment
    /// (snapshotting current course fees) atomically in one transaction.
    /// </summary>
    Task<AdmissionResult> AdmitAsync(AdmitStudentRequest request, CancellationToken cancellationToken = default);
}
