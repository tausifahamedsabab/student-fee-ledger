using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Students;

/// <summary>One enrollment in the student-details view, with its money state.</summary>
public sealed record EnrollmentBalanceResult(
    Enrollment Enrollment,
    long NetPaidAmount,
    long OutstandingAmount);

public sealed record StudentDetailsResult(
    Student Student,
    IReadOnlyList<EnrollmentBalanceResult> Enrollments);

public interface IStudentService
{
    Task<PagedResult<Student>> SearchAsync(
        Guid? branchId = null,
        string? searchTerm = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<Student> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Student with all enrollments (including snapshotted courses) and, per
    /// enrollment, the net paid amount (payments minus reversals, whole Taka)
    /// and outstanding balance after discount.
    /// </summary>
    Task<StudentDetailsResult> GetDetailsAsync(Guid id, CancellationToken cancellationToken = default);
}
