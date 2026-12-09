using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence.Repositories;

public sealed class PaymentRepository : IPaymentRepository
{
    private readonly LedgerDbContext _context;

    public PaymentRepository(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.Payments
            .Include(x => x.Reversal)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        await _context.Payments.AddAsync(payment, cancellationToken);
    }

    public async Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reversal);
        await _context.PaymentReversals.AddAsync(reversal, cancellationToken);
    }

    public async Task<IReadOnlyList<Payment>> ListByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
        => await _context.Payments
            .AsNoTracking()
            .Include(x => x.Reversal)
            .Where(x => x.EnrollmentId == enrollmentId)
            .OrderByDescending(x => x.PaidAtUtc)
            .ThenByDescending(x => x.ReceiptNumber)
            .ToListAsync(cancellationToken);

    public async Task<long> GetNetPaidAmountAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var amounts = await _context.Payments
            .AsNoTracking()
            .Where(p => p.EnrollmentId == enrollmentId)
            .Select(p => new
            {
                p.Amount,
                ReversalAmount = p.Reversal != null ? p.Reversal.Amount : 0L,
            })
            .ToListAsync(cancellationToken);

        long netPaid = 0;
        foreach (var row in amounts)
        {
            netPaid = checked(netPaid + row.Amount - row.ReversalAmount);
        }

        return netPaid;
    }

    public async Task<IReadOnlyList<Payment>> GetByBranchAndPaidAtUtcRangeAsync(
        Guid branchId,
        DateTimeOffset fromUtcInclusive,
        DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken = default)
        => await _context.Payments
            .AsNoTracking()
            .Include(x => x.Reversal)
            .Where(x => x.BranchId == branchId
                && x.PaidAtUtc >= fromUtcInclusive
                && x.PaidAtUtc < toUtcExclusive)
            .OrderBy(x => x.PaidAtUtc)
            .ThenBy(x => x.ReceiptNumber)
            .ToListAsync(cancellationToken);
}
