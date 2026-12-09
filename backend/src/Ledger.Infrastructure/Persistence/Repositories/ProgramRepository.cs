using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence.Repositories;

public sealed class ProgramRepository : IProgramRepository
{
    private readonly LedgerDbContext _context;

    public ProgramRepository(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<Program?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.Programs
            .Include(x => x.Courses)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task AddAsync(Program program, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(program);
        await _context.Programs.AddAsync(program, cancellationToken);
    }

    public async Task<(IReadOnlyList<Program> Items, int TotalCount)> ListAsync(
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Programs.AsNoTracking().AsQueryable();
        var totalCount = await query.CountAsync(cancellationToken);

        // AsSplitQuery: one query for the page of programs, one for their
        // courses (avoids cartesian explosion and N+1 navigation loads).
        var items = await query
            .Include(x => x.Courses)
            .AsSplitQuery()
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}
