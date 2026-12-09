using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Students;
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
        => await _context.Students
            .Include(x => x.StudentCourses)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task AddAsync(Student student, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(student);
        await _context.Students.AddAsync(student, cancellationToken);
    }

    public async Task<Student?> LockByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.Students
            .FromSqlInterpolated($"SELECT * FROM students WHERE id = {id} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<(IReadOnlyList<StudentListItemDto> Items, int TotalCount)> SearchListAsync(
        Guid? branchId,
        Guid? programId,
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

        if (programId.HasValue)
        {
            query = query.Where(s => s.ProgramId == programId.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var pattern = $"%{EscapeLikePattern(searchTerm.Trim())}%";
            query = query.Where(s =>
                EF.Functions.ILike(s.Name, pattern)
                || EF.Functions.ILike(s.Mobile, pattern));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        // Fully SQL-translated projection: program/branch names via joins and
        // totalPaid = SUM(non-reversed payments) computed in the database;
        // paging happens before projection materialization. No payment rows
        // are loaded into memory.
        var items = await query
            .OrderByDescending(s => s.CreatedAtUtc)
            .ThenBy(s => s.Id)
            .Skip(skip)
            .Take(take)
            .Select(s => new StudentListItemDto(
                s.Id,
                s.Name,
                s.Mobile,
                s.ProgramId,
                s.Program.Name,
                s.BranchId,
                s.Branch.Name,
                s.DiscountPercent,
                s.TotalFee,
                s.TotalDiscount,
                s.TotalPayable,
                s.Payments.Where(p => p.Reversal == null).Sum(p => (long?)p.Amount) ?? 0L,
                s.TotalPayable - (s.Payments.Where(p => p.Reversal == null).Sum(p => (long?)p.Amount) ?? 0L),
                s.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    private static string EscapeLikePattern(string value)
        => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
