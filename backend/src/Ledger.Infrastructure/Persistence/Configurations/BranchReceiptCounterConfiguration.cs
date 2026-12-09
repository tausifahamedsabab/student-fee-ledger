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
                "ck_branch_receipt_counters_last_number",
                "\"last_number\" >= 0"));
        // Required schema: branch_id PRIMARY KEY + FK; last_number BIGINT.
        builder.HasKey(x => x.BranchId);

        builder.Property(x => x.BranchId)
            .HasColumnName("branch_id")
            .ValueGeneratedNever()
            .IsRequired();
        // Client-managed counter value. NEVER backed by a PostgreSQL
        // sequence: incremented with UPDATE ... RETURNING inside the
        // payment transaction (see ReceiptNumberAllocator).
        builder.Property(x => x.LastNumber)
            .HasColumnName("last_number")
            .HasColumnType("bigint")
            .HasDefaultValue(0L)
            .ValueGeneratedNever()
            .IsRequired();

        builder.HasOne(x => x.Branch)
            .WithOne(x => x.ReceiptCounter)
            .HasForeignKey<BranchReceiptCounter>(x => x.BranchId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
