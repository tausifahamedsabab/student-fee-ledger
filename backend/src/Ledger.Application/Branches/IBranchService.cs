using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Branches;

public sealed record CreateBranchRequest(string Name, string Code);

/// <summary>Read DTO for branch list/detail responses (also the cache payload shape).</summary>
public sealed record BranchDto(Guid Id, string Name, string Code)
{
    public static BranchDto From(Branch branch) => new(branch.Id, branch.Name, branch.Code);
}

public interface IBranchService
{
    /// <summary>
    /// Creates a branch together with its receipt counter in one transaction
    /// and invalidates the cached branch list on success. A duplicate branch
    /// code surfaces as a database unique-constraint violation (409).
    /// </summary>
    Task<Branch> CreateAsync(CreateBranchRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<BranchDto>> ListAsync(
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<BranchDto> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
