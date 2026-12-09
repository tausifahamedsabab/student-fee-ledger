using Ledger.Domain.Entities;
using Ledger.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<Enrollment> builder)
    {
        builder.ToTable("enrollments", t =>
            t.HasCheckConstraint(
                "ck_enrollments_discount_percent",
                "\"discount_percent\" >= 0 AND \"discount_percent\" <= 100"));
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
        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();
        // Discount percent: decimal (numeric), never a floating-point type.
        builder.Property(x => x.DiscountPercent)
            .HasColumnName("discount_percent")
            .HasColumnType("numeric(9,4)")
            .HasPrecision(9, 4)
            .IsRequired();
        builder.Property(x => x.EnrolledAtUtc)
            .HasColumnName("enrolled_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(x => x.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(x => x.StudentId)
            .HasDatabaseName("ix_enrollments_student_id");
        builder.HasIndex(x => x.BranchId)
            .HasDatabaseName("ix_enrollments_branch_id");

        builder.HasOne(x => x.Student)
            .WithMany(x => x.Enrollments)
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Branch)
            .WithMany(x => x.Enrollments)
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        // EnrollmentCourse rows are children of the enrollment aggregate,
        // backed by the private field so the collection stays read-only.
        builder.HasMany(x => x.EnrollmentCourses)
            .WithOne(x => x.Enrollment)
            .HasForeignKey(x => x.EnrollmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.EnrollmentCourses)
            .HasField("_enrollmentCourses")
            .UsePropertyAccessMode(PropertyAccessMode.PreferField);

        builder.HasMany(x => x.Payments)
            .WithOne(x => x.Enrollment)
            .HasForeignKey(x => x.EnrollmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
