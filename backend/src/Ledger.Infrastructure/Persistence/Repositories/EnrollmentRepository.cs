using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence.Repositories;

public sealed class EnrollmentRepository : IEnrollmentRepository
{
    private readonly LedgerDbContext _context;

    public EnrollmentRepository(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<Enrollment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.Enrollments
            .Include(x => x.EnrollmentCourses)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        await _context.Enrollments.AddAsync(enrollment, cancellationToken);
    }

    public async Task<IReadOnlyList<Enrollment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
        => await _context.Enrollments
            .AsNoTracking()
            .Include(x => x.EnrollmentCourses)
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.EnrolledAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<Enrollment> Items, int TotalCount)> ListAsync(
        Guid? studentId,
        Guid? branchId,
        EnrollmentStatus? status,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Enrollments.AsNoTracking().Include(x => x.EnrollmentCourses).AsQueryable();

        if (studentId.HasValue)
        {
            query = query.Where(e => e.StudentId == studentId.Value);
        }

        if (branchId.HasValue)
        {
            query = query.Where(e => e.BranchId == branchId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(e => e.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(e => e.EnrolledAtUtc)
            .ThenBy(e => e.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}
