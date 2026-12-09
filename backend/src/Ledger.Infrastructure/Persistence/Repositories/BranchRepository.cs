using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence.Repositories;

public sealed class BranchRepository : IBranchRepository
{
    private readonly LedgerDbContext _context;

    public BranchRepository(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.Branches.FindAsync(new object[] { id }, cancellationToken);

    public async Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(branch);
        await _context.Branches.AddAsync(branch, cancellationToken);
    }

    public async Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
        bool activeOnly,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Branches.AsNoTracking().AsQueryable();
        if (activeOnly)
        {
            query = query.Where(b => b.IsActive);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(b => b.Name)
            .ThenBy(b => b.Code)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}
