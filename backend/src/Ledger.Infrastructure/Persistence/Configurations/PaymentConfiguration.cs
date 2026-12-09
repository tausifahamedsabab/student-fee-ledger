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
        });
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.StudentId)
            .HasColumnName("student_id")
            .IsRequired();
        builder.Property(x => x.BranchId)
            .HasColumnName("branch_id")
            .IsRequired();
        // Required schema: receipt_no CHAR(10) UNIQUE (globally unique;
        // branch prefix + zero-padded sequence). Client-assigned from the
        // transactional counter — never database-generated.
        builder.Property(x => x.ReceiptNo)
            .HasColumnName("receipt_no")
            .HasColumnType("char(10)")
            .ValueGeneratedNever()
            .IsRequired();
        builder.Property(x => x.Amount)
            .HasColumnName("amount")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.ReceivedAtUtc)
            .HasColumnName("received_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(x => x.ReceiptNo)
            .IsUnique()
            .HasDatabaseName("ux_payments_receipt_no");
        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("ux_payments_idempotency_key");
        // Required indexes: payments(branch_id, received_at), payments(student_id).
        builder.HasIndex(x => new { x.BranchId, x.ReceivedAtUtc })
            .HasDatabaseName("ix_payments_branch_received_at");
        builder.HasIndex(x => x.StudentId)
            .HasDatabaseName("ix_payments_student_id");

        builder.HasOne(x => x.Student)
            .WithMany(x => x.Payments)
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Branch)
            .WithMany(x => x.Payments)
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Reversal)
            .WithOne(x => x.Payment)
            .HasForeignKey<PaymentReversal>(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
