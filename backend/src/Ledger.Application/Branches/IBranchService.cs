using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Branches;

public sealed record CreateBranchRequest(string Name, string Code, string? Address = null);

public interface IBranchService
{
    /// <summary>
    /// Creates a branch together with its receipt counter in one transaction,
    /// so receipt allocation can never reference a branch without a counter.
    /// A duplicate branch code surfaces as a database unique-constraint
    /// violation (mapped to 409 by the API layer).
    /// </summary>
    Task<Branch> CreateAsync(CreateBranchRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<Branch>> ListAsync(
        bool activeOnly = false,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<Branch> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
