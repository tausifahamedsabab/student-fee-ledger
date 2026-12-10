using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Reports;
using Ledger.Application.Students;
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

    public async Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        => await _context.Payments
            .Include(x => x.Reversal)
            .FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

    public async Task<PaymentReversal?> GetReversalByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        => await _context.PaymentReversals
            .FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

    public async Task<PaymentReversal?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
        => await _context.PaymentReversals
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.PaymentId == paymentId, cancellationToken);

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

    public async Task<IReadOnlyList<Payment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
        => await _context.Payments
            .AsNoTracking()
            .Include(x => x.Reversal)
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.ReceivedAtUtc)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PaymentHistoryItem>> ListHistoryByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
        => await _context.Payments
            .AsNoTracking()
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.ReceivedAtUtc)
            .ThenByDescending(x => x.Id)
            .Select(p => new PaymentHistoryItem(
                p.Id,
                p.ReceiptNo,
                p.Amount,
                p.ReceivedAtUtc,
                p.BranchId,
                p.Branch.Name,
                p.Reversal != null,
                p.Reversal != null ? p.Reversal.Reason : null,
                p.Reversal != null ? p.Reversal.ReversedAtUtc : (DateTimeOffset?)null))
            .ToListAsync(cancellationToken);

    public async Task<long> GetNetPaidAmountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
    {
        // Database-side aggregate (same predicate the student list
        // projection uses): SUM of amounts for payments with no reversal.
        // The nullable selector makes SUM over zero rows evaluate to null
        // in SQL, which coalesces to zero here. Runs on the caller's
        // connection/transaction (inside the student-row lock during
        // collection and reversal) and is fully parameterized by EF.
        var netPaid = await _context.Payments
            .AsNoTracking()
            .Where(p => p.StudentId == studentId && p.Reversal == null)
            .SumAsync(p => (long?)p.Amount, cancellationToken);

        return netPaid ?? 0L;
    }

    public async Task<IReadOnlyList<Payment>> GetByBranchAndReceivedAtUtcRangeAsync(
        Guid branchId,
        DateTimeOffset fromUtcInclusive,
        DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken = default)
        => await _context.Payments
            .AsNoTracking()
            .Include(x => x.Reversal)
            .Where(x => x.BranchId == branchId
                && x.ReceivedAtUtc >= fromUtcInclusive
                && x.ReceivedAtUtc < toUtcExclusive)
            .OrderBy(x => x.ReceivedAtUtc)
            .ThenBy(x => x.ReceiptNo)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DailyReversalItem>> GetReversalsByBranchAndReversedAtRangeAsync(
        Guid branchId,
        DateTimeOffset fromUtcInclusive,
        DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken = default)
        => await _context.PaymentReversals
            .AsNoTracking()
            .Where(r => r.Payment.BranchId == branchId
                && r.ReversedAtUtc >= fromUtcInclusive
                && r.ReversedAtUtc < toUtcExclusive)
            .OrderBy(r => r.ReversedAtUtc)
            .ThenBy(r => r.Id)
            .Select(r => new DailyReversalItem(
                r.Id,
                r.PaymentId,
                r.Payment.ReceiptNo,
                r.Reason,
                r.ReversedAtUtc,
                r.Payment.Amount,
                r.Payment.StudentId,
                r.Payment.Student.Name))
            .ToListAsync(cancellationToken);
}
