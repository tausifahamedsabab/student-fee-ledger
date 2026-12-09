namespace Ledger.Application.Common.Interfaces;

/// <summary>
/// Transaction boundary for application services. All writes performed by
/// <paramref name="action"/> (including receipt-number allocation via
/// <see cref="Ledger.Application.Persistence.IReceiptNumberAllocator"/>)
/// commit or roll back together.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default);
}
