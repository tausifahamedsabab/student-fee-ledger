using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> builder)
    {
        builder.ToTable("students");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.BranchId)
            .HasColumnName("branch_id")
            .IsRequired();
        builder.Property(x => x.FullName)
            .HasColumnName("full_name")
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.StudentCode)
            .HasColumnName("student_code")
            .HasMaxLength(50);
        builder.Property(x => x.Phone)
            .HasColumnName("phone")
            .HasMaxLength(30);
        builder.Property(x => x.Email)
            .HasColumnName("email")
            .HasMaxLength(256);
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

        // Student codes are unique within a branch. PostgreSQL permits
        // multiple NULLs, so students without a code are unaffected.
        builder.HasIndex(x => new { x.BranchId, x.StudentCode })
            .IsUnique()
            .HasDatabaseName("ux_students_branch_code");
        builder.HasIndex(x => x.BranchId)
            .HasDatabaseName("ix_students_branch_id");

        builder.HasOne(x => x.Branch)
            .WithMany(x => x.Students)
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Enrollments)
            .WithOne(x => x.Student)
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
