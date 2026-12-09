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

    /// <summary>Searches by name or mobile (case-insensitive substring).</summary>
    Task<(IReadOnlyList<Student> Items, int TotalCount)> SearchAsync(
        Guid? branchId,
        Guid? programId,
        string? searchTerm,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
