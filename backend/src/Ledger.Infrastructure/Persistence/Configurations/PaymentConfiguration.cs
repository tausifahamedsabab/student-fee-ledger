using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", t =>
        {
            t.HasCheckConstraint("ck_payments_amount", "\"amount\" > 0");
            t.HasCheckConstraint("ck_payments_receipt_number", "\"receipt_number\" > 0");
        });
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.BranchId)
            .HasColumnName("branch_id")
            .IsRequired();
        builder.Property(x => x.EnrollmentId)
            .HasColumnName("enrollment_id")
            .IsRequired();
        // Gapless numbers come from the branch_receipt_counters table inside
        // the insert transaction. ValueGeneratedNever makes it explicit that
        // no PostgreSQL-generated value is involved.
        builder.Property(x => x.ReceiptNumber)
            .HasColumnName("receipt_number")
            .HasColumnType("bigint")
            .ValueGeneratedNever()
            .IsRequired();
        // Whole Taka: bigint (long).
        builder.Property(x => x.Amount)
            .HasColumnName("amount")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.Method)
            .HasColumnName("method")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(x => x.PaidAtUtc)
            .HasColumnName("paid_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.ReceivedBy)
            .HasColumnName("received_by")
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.Notes)
            .HasColumnName("notes")
            .HasMaxLength(1000);
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        // Receipt numbers are unique (and therefore gapless given the
        // transactional counter) within each branch.
        builder.HasIndex(x => new { x.BranchId, x.ReceiptNumber })
            .IsUnique()
            .HasDatabaseName("ux_payments_branch_receipt_number");
        builder.HasIndex(x => x.EnrollmentId)
            .HasDatabaseName("ix_payments_enrollment_id");

        builder.HasOne(x => x.Branch)
            .WithMany(x => x.Payments)
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Enrollment)
            .WithMany(x => x.Payments)
            .HasForeignKey(x => x.EnrollmentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Reversal)
            .WithOne(x => x.Payment)
            .HasForeignKey<PaymentReversal>(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
