using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence;

public class LedgerDbContext : DbContext
{
    public LedgerDbContext(DbContextOptions<LedgerDbContext> options)
        : base(options)
    {
    }

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<Student> Students => Set<Student>();

    public DbSet<Course> Courses => Set<Course>();

    public DbSet<Enrollment> Enrollments => Set<Enrollment>();

    public DbSet<EnrollmentCourse> EnrollmentCourses => Set<EnrollmentCourse>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<PaymentReversal> PaymentReversals => Set<PaymentReversal>();

    public DbSet<BranchReceiptCounter> BranchReceiptCounters => Set<BranchReceiptCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LedgerDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }

    public override int SaveChanges()
    {
        GuardImmutablePayments();
        return base.SaveChanges();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardImmutablePayments();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        GuardImmutablePayments();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Payments (and their reversals) are append-only. Any attempt to update
    /// or delete one through EF Core is rejected here; the domain types also
    /// expose no mutators, and receipt allocation uses raw SQL on the counter
    /// table, which is unaffected by this guard.
    /// </summary>
    private void GuardImmutablePayments()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            var isImmutablePaymentRecord =
                entry.Entity is Payment or PaymentReversal;

            if (!isImmutablePaymentRecord)
            {
                continue;
            }

            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException(
                    $"{entry.Entity.GetType().Name} records are immutable and cannot be updated or deleted. " +
                    "Use a PaymentReversal to correct a payment.");
            }
        }
    }
}
