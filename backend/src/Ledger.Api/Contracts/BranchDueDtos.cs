using Ledger.Application.Reports;

namespace Ledger.Api.Contracts;

/// <summary>
/// Outstanding due for one program. `StudentCount` counts only students
/// with a positive outstanding due.
/// </summary>
public sealed record BranchDueProgramResponse(
    Guid ProgramId,
    string ProgramName,
    int StudentCount,
    long TotalDueAmount)
{
    public static BranchDueProgramResponse From(BranchDueProgramResult result)
        => new(result.ProgramId, result.ProgramName, result.StudentCount, result.TotalDueAmount);
}

/// <summary>
/// Branch outstanding-dues report: branch total (sum of program rows) and
/// the number of students with a positive due. All amounts are whole Taka
/// computed in PostgreSQL with the student-details due formula.
/// </summary>
public sealed record BranchDueReportResponse(
    Guid BranchId,
    string BranchName,
    string BranchCode,
    long TotalDueAmount,
    int StudentCount,
    IReadOnlyList<BranchDueProgramResponse> Programs)
{
    public static BranchDueReportResponse From(BranchDueReportResult result)
        => new(
            result.BranchId,
            result.BranchName,
            result.BranchCode,
            result.TotalDueAmount,
            result.StudentCount,
            result.Programs.Select(BranchDueProgramResponse.From).ToList());
}
