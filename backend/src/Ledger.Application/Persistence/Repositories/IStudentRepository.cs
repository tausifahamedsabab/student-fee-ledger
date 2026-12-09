using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

public interface IStudentRepository
{
    Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Student student, CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches students by name, student code or phone (case-insensitive
    /// substring match), optionally restricted to one branch.
    /// </summary>
    Task<(IReadOnlyList<Student> Items, int TotalCount)> SearchAsync(
        Guid? branchId,
        string? searchTerm,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
