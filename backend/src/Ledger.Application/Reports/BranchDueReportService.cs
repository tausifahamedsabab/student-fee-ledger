using Ledger.Application.Common.Exceptions;
using Ledger.Application.Persistence.Repositories;

namespace Ledger.Application.Reports;

/// <summary>
/// Read-only branch dues report. Aggregation happens in PostgreSQL
/// (see <see cref="IStudentRepository.GetBranchDueProgramsAsync"/>); this
/// service only resolves the branch (404 when unknown) and sums the
/// already-aggregated program rows. No financial values are cached.
/// </summary>
public sealed class BranchDueReportService(
    IBranchRepository branches,
    IStudentRepository students) : IBranchDueReportService
{
    public async Task<BranchDueReportResult> GetAsync(
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        var branch = await branches.GetByIdAsync(branchId, cancellationToken)
            ?? throw new NotFoundException("Branch", branchId);

        var programs = await students.GetBranchDueProgramsAsync(branchId, cancellationToken);

        long totalDue = 0;
        var studentCount = 0;
        foreach (var program in programs)
        {
            totalDue = checked(totalDue + program.TotalDueAmount);
            studentCount = checked(studentCount + program.StudentCount);
        }

        return new BranchDueReportResult(
            branch.Id,
            branch.Name,
            branch.Code,
            totalDue,
            studentCount,
            programs);
    }
}
