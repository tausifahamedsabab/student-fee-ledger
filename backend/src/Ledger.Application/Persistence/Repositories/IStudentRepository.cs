using Ledger.Application.Students;
using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

public interface IStudentRepository
{
    /// <returns>The student including snapshotted courses, or null.</returns>
    Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Student student, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the student row (SELECT … FOR UPDATE) inside the caller's
    /// transaction, serializing concurrent payments for the same student
    /// so due-amount validation cannot race. Returns null when missing.
    /// </summary>
    Task<Student?> LockByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches by name or mobile (case-insensitive substring) and projects
    /// list rows — program/branch names plus SQL-computed totalPaid
    /// (non-reversed payments only) and due — paged in the database,
    /// ordered by created_at descending, then id.
    /// </summary>
    Task<(IReadOnlyList<StudentListItemDto> Items, int TotalCount)> SearchListAsync(
        Guid? branchId,
        Guid? programId,
        string? searchTerm,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
