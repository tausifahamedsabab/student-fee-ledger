using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class PaymentReversalConfiguration : IEntityTypeConfiguration<PaymentReversal>
{
    public void Configure(EntityTypeBuilder<PaymentReversal> builder)
    {
        builder.ToTable("payment_reversals");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.PaymentId)
            .HasColumnName("payment_id")
            .IsRequired();
        builder.Property(x => x.Reason)
            .HasColumnName("reason")
            .HasMaxLength(1000)
            .IsRequired();
        builder.Property(x => x.ReversedAtUtc)
            .HasColumnName("reversed_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasMaxLength(100)
            .IsRequired();

        // Required: payment_id UNIQUE (one reversal per payment) and
        // idempotency_key UNIQUE; index on reversed_at.
        builder.HasIndex(x => x.PaymentId)
            .IsUnique()
            .HasDatabaseName("ux_payment_reversals_payment_id");
        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("ux_payment_reversals_idempotency_key");
        builder.HasIndex(x => x.ReversedAtUtc)
            .HasDatabaseName("ix_payment_reversals_reversed_at");

        builder.HasOne(x => x.Payment)
            .WithOne(x => x.Reversal)
            .HasForeignKey<PaymentReversal>(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
