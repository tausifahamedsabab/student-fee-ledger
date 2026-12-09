using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.Application.Persistence.Repositories;

public interface IEnrollmentRepository
{
    /// <returns>The enrollment including its courses, or null if not found.</returns>
    Task<Enrollment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken = default);

    /// <returns>Enrollments of a student including their courses, newest enrollment first.</returns>
    Task<IReadOnlyList<Enrollment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Enrollment> Items, int TotalCount)> ListAsync(
        Guid? studentId,
        Guid? branchId,
        EnrollmentStatus? status,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
