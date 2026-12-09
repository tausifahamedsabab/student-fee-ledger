using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence.Repositories;

public sealed class StudentRepository : IStudentRepository
{
    private readonly LedgerDbContext _context;

    public StudentRepository(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.Students.FindAsync(new object[] { id }, cancellationToken);

    public async Task AddAsync(Student student, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(student);
        await _context.Students.AddAsync(student, cancellationToken);
    }

    public async Task<(IReadOnlyList<Student> Items, int TotalCount)> SearchAsync(
        Guid? branchId,
        string? searchTerm,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Students.AsNoTracking().AsQueryable();

        if (branchId.HasValue)
        {
            query = query.Where(s => s.BranchId == branchId.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var pattern = $"%{EscapeLikePattern(searchTerm.Trim())}%";
            query = query.Where(s =>
                EF.Functions.ILike(s.FullName, pattern)
                || (s.StudentCode != null && EF.Functions.ILike(s.StudentCode, pattern))
                || (s.Phone != null && EF.Functions.ILike(s.Phone, pattern)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(s => s.FullName)
            .ThenBy(s => s.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    private static string EscapeLikePattern(string value)
        => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
