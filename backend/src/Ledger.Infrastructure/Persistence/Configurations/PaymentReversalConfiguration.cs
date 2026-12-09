using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class PaymentReversalConfiguration : IEntityTypeConfiguration<PaymentReversal>
{
    public void Configure(EntityTypeBuilder<PaymentReversal> builder)
    {
        builder.ToTable("payment_reversals", t =>
            t.HasCheckConstraint("ck_payment_reversals_amount", "\"amount\" > 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.PaymentId)
            .HasColumnName("payment_id")
            .IsRequired();
        // Whole Taka: bigint (long).
        builder.Property(x => x.Amount)
            .HasColumnName("amount")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.Reason)
            .HasColumnName("reason")
            .HasMaxLength(1000)
            .IsRequired();
        builder.Property(x => x.ReversedBy)
            .HasColumnName("reversed_by")
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.ReversedAtUtc)
            .HasColumnName("reversed_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        // One reversal per payment at most (enforced by PostgreSQL).
        builder.HasIndex(x => x.PaymentId)
            .IsUnique()
            .HasDatabaseName("ux_payment_reversals_payment_id");

        builder.HasOne(x => x.Payment)
            .WithOne(x => x.Reversal)
            .HasForeignKey<PaymentReversal>(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
