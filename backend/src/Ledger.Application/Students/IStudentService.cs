using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Students;

/// <summary>
/// One row of the student list: identity + program/branch names and the
/// money state computed in SQL (totalPaid excludes reversed payments;
/// due = totalPayable − totalPaid, never stored).
/// </summary>
public sealed record StudentListItemDto(
    Guid Id,
    string Name,
    string Mobile,
    Guid ProgramId,
    string ProgramName,
    Guid BranchId,
    string BranchName,
    decimal DiscountPercent,
    long TotalFee,
    long TotalDiscount,
    long TotalPayable,
    long TotalPaid,
    long Due,
    DateTimeOffset CreatedAtUtc);

/// <summary>One payment row in the student payment history (reversed payments included).</summary>
public sealed record PaymentHistoryItem(
    Guid Id,
    string ReceiptNo,
    long Amount,
    DateTimeOffset ReceivedAtUtc,
    Guid BranchId,
    string BranchName,
    bool IsReversed,
    string? ReversalReason,
    DateTimeOffset? ReversedAtUtc);

/// <summary>
/// Student aggregate view: snapshotted courses, money paid so far, the
/// calculated due (stored total_payable − SUM(non-reversed payments)),
/// and the full payment history (reversed payments included).
/// </summary>
public sealed record StudentDetailsResult(
    Student Student,
    long NetPaidAmount,
    long DueAmount,
    IReadOnlyList<PaymentHistoryItem> Payments);

public interface IStudentService
{
    Task<PagedResult<StudentListItemDto>> SearchAsync(
        Guid? branchId = null,
        Guid? programId = null,
        string? searchTerm = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<Student> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<StudentDetailsResult> GetDetailsAsync(Guid id, CancellationToken cancellationToken = default);
}
