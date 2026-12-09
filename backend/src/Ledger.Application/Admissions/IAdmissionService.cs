using Ledger.Domain.Entities;

namespace Ledger.Application.Admissions;

public sealed record AdmitStudentRequest(
    Guid BranchId,
    Guid ProgramId,
    string Name,
    string Mobile,
    IReadOnlyList<Guid> CourseIds,
    decimal DiscountPercent = 0m);

public sealed record AdmissionResult(Student Student);

public interface IAdmissionService
{
    /// <summary>
    /// Admits a student: snapshots each selected course's name/fee and
    /// per-course discount/payable, stores student totals, all atomically.
    /// </summary>
    Task<AdmissionResult> AdmitAsync(AdmitStudentRequest request, CancellationToken cancellationToken = default);
}
