using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Ledger.Infrastructure.Persistence;

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly LedgerDbContext _context;

    public UnitOfWork(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => await _context.SaveChangesAsync(cancellationToken);

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await action(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);

            // Detach everything tracked by the failed transaction: callers
            // may query again on this scoped context (e.g. idempotency
            // replay lookups), and a half-attached graph left behind by a
            // rolled-back insert would otherwise trip EF's relationship
            // fixup ("association severed") on the next query.
            _context.ChangeTracker.Clear();

            // Translate PostgreSQL unique violations (23505) into an
            // application-level exception after rollback, so services can
            // implement idempotent-replay handling without EF/Npgsql types.
            if (ex is DbUpdateException { InnerException: PostgresException { SqlState: "23505" } })
            {
                throw new DuplicateKeyException(
                    "A record with the same unique value already exists.", ex);
            }

            throw;
        }
    }
}
