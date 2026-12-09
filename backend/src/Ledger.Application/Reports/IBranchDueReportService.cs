namespace Ledger.Application.Reports;

/// <summary>
/// Outstanding due for one program in a branch. <see cref="StudentCount"/>
/// counts only students with a positive outstanding due; a program whose
/// students are all fully paid therefore reports 0 / 0.
/// </summary>
public sealed record BranchDueProgramResult(
    Guid ProgramId,
    string ProgramName,
    int StudentCount,
    long TotalDueAmount);

/// <summary>
/// Branch-wide outstanding dues: totals are the sums of the per-program
/// rows (students with due &gt; 0 only). Due uses exactly the student-details
/// formula: `totalPayable − SUM(non-reversed payments)`.
/// </summary>
public sealed record BranchDueReportResult(
    Guid BranchId,
    string BranchName,
    string BranchCode,
    long TotalDueAmount,
    int StudentCount,
    IReadOnlyList<BranchDueProgramResult> Programs);

public interface IBranchDueReportService
{
    /// <exception cref="Ledger.Application.Common.Exceptions.NotFoundException">
    /// Thrown when the branch does not exist.
    /// </exception>
    Task<BranchDueReportResult> GetAsync(Guid branchId, CancellationToken cancellationToken = default);
}
