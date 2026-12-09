using Ledger.Domain.Entities;

namespace Ledger.Application.Admissions;

public sealed record AdmitStudentRequest(
    Guid BranchId,
    Guid ProgramId,
    string Name,
    string Mobile,
    IReadOnlyList<Guid> CourseIds,
    decimal DiscountPercent = 0m);

/// <summary>Admission outcome: the created student (with snapshots) plus its branch and program.</summary>
public sealed record AdmissionResult(Student Student, Branch Branch, Program Program);

public interface IAdmissionService
{
    /// <summary>
    /// Admits a student: snapshots each selected course's name/fee and the
    /// allocated discount/payable (via the pure FeeCalculator rules) and
    /// stores student totals, all atomically in one transaction.
    /// </summary>
    Task<AdmissionResult> AdmitAsync(AdmitStudentRequest request, CancellationToken cancellationToken = default);
}
