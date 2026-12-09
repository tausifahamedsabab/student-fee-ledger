using System.ComponentModel.DataAnnotations;
using Ledger.Application.Branches;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreateBranchRequest(
    [Required, MaxLength(200)] string Name,
    // Exactly 3 characters (backend CHAR(3)); validated in the domain too.
    [Required, MinLength(3), MaxLength(3)] string Code);

public sealed record BranchResponse(Guid Id, string Name, string Code)
{
    public static BranchResponse From(Branch branch)
        => new(branch.Id, branch.Name, branch.Code);

    public static BranchResponse From(BranchDto branch)
        => new(branch.Id, branch.Name, branch.Code);
}
