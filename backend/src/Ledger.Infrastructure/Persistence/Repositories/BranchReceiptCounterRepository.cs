using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence.Repositories;

public sealed class BranchReceiptCounterRepository : IBranchReceiptCounterRepository
{
    private readonly LedgerDbContext _context;

    public BranchReceiptCounterRepository(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<BranchReceiptCounter?> GetByBranchIdAsync(Guid branchId, CancellationToken cancellationToken = default)
        => await _context.BranchReceiptCounters.FindAsync(new object[] { branchId }, cancellationToken);

    public async Task AddAsync(BranchReceiptCounter counter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(counter);
        await _context.BranchReceiptCounters.AddAsync(counter, cancellationToken);
    }
}
