using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> builder)
    {
        builder.ToTable("courses", t =>
            t.HasCheckConstraint("ck_courses_fee_amount", "\"fee_amount\" >= 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.BranchId)
            .HasColumnName("branch_id")
            .IsRequired();
        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.Code)
            .HasColumnName("code")
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(1000);
        // Whole Taka: bigint (long), never a floating-point type.
        builder.Property(x => x.FeeAmount)
            .HasColumnName("fee_amount")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.DurationMonths)
            .HasColumnName("duration_months");
        builder.Property(x => x.IsActive)
            .HasColumnName("is_active")
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(x => new { x.BranchId, x.Code })
            .IsUnique()
            .HasDatabaseName("ux_courses_branch_code");
        builder.HasIndex(x => x.BranchId)
            .HasDatabaseName("ix_courses_branch_id");

        builder.HasOne(x => x.Branch)
            .WithMany(x => x.Courses)
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.EnrollmentCourses)
            .WithOne(x => x.Course)
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
