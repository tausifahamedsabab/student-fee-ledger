using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence.Repositories;

public sealed class CourseRepository : ICourseRepository
{
    private readonly LedgerDbContext _context;

    public CourseRepository(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<Course?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.Courses.FindAsync(new object[] { id }, cancellationToken);

    public async Task AddAsync(Course course, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(course);
        await _context.Courses.AddAsync(course, cancellationToken);
    }

    public async Task<(IReadOnlyList<Course> Items, int TotalCount)> ListAsync(
        Guid? branchId,
        bool? activeOnly,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Courses.AsNoTracking().AsQueryable();

        if (branchId.HasValue)
        {
            query = query.Where(c => c.BranchId == branchId.Value);
        }

        if (activeOnly.HasValue)
        {
            query = query.Where(c => c.IsActive == activeOnly.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(c => c.Code)
            .ThenBy(c => c.Name)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}
