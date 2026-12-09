using System.ComponentModel.DataAnnotations;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreateBranchRequest(
    [Required, MaxLength(200)] string Name,
    [Required, MaxLength(50)] string Code,
    [MaxLength(500)] string? Address = null);

public sealed record BranchResponse(
    Guid Id,
    string Name,
    string Code,
    string? Address,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static BranchResponse From(Branch branch)
        => new(
            branch.Id,
            branch.Name,
            branch.Code,
            branch.Address,
            branch.IsActive,
            branch.CreatedAtUtc,
            branch.UpdatedAtUtc);
}
