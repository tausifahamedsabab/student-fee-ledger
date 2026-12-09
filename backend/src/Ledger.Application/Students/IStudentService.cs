using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Students;

/// <summary>
/// Student aggregate view: snapshotted courses, money paid so far, and the
/// calculated due (stored total_payable − SUM(non-reversed payments)).
/// </summary>
public sealed record StudentDetailsResult(
    Student Student,
    long NetPaidAmount,
    long DueAmount);

public interface IStudentService
{
    Task<PagedResult<Student>> SearchAsync(
        Guid? branchId = null,
        Guid? programId = null,
        string? searchTerm = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<Student> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<StudentDetailsResult> GetDetailsAsync(Guid id, CancellationToken cancellationToken = default);
}
