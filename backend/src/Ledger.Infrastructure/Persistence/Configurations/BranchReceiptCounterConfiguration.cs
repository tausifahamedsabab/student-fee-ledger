using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class BranchReceiptCounterConfiguration : IEntityTypeConfiguration<BranchReceiptCounter>
{
    public void Configure(EntityTypeBuilder<BranchReceiptCounter> builder)
    {
        builder.ToTable("branch_receipt_counters", t =>
            t.HasCheckConstraint(
                "ck_branch_receipt_counters_last_receipt_number",
                "\"last_receipt_number\" >= 0"));
        // BranchId is both the primary key and the FK to branches (1:1).
        builder.HasKey(x => x.BranchId);

        builder.Property(x => x.BranchId)
            .HasColumnName("branch_id")
            .ValueGeneratedNever()
            .IsRequired();
        // Client-managed counter value. NEVER backed by a PostgreSQL-generated value: it is incremented with UPDATE ... RETURNING inside the
        // payment transaction (see ReceiptNumberAllocator).
        builder.Property(x => x.LastReceiptNumber)
            .HasColumnName("last_receipt_number")
            .HasColumnType("bigint")
            .HasDefaultValue(0L)
            .ValueGeneratedNever()
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne(x => x.Branch)
            .WithOne(x => x.ReceiptCounter)
            .HasForeignKey<BranchReceiptCounter>(x => x.BranchId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
