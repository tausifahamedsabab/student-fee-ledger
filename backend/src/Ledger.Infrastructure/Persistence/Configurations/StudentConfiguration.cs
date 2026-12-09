using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> builder)
    {
        builder.ToTable("students", t =>
        {
            t.HasCheckConstraint(
                "ck_students_discount_percent",
                "\"discount_percent\" >= 0 AND \"discount_percent\" <= 100");
            t.HasCheckConstraint("ck_students_totals_non_negative",
                "\"total_fee\" >= 0 AND \"total_discount\" >= 0 AND \"total_payable\" >= 0");
            t.HasCheckConstraint("ck_students_total_payable",
                "\"total_payable\" = \"total_fee\" - \"total_discount\"");
        });
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.Mobile)
            .HasColumnName("mobile")
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(x => x.ProgramId)
            .HasColumnName("program_id")
            .IsRequired();
        builder.Property(x => x.BranchId)
            .HasColumnName("branch_id")
            .IsRequired();
        // Required schema: discount_percent NUMERIC(5,2).
        builder.Property(x => x.DiscountPercent)
            .HasColumnName("discount_percent")
            .HasColumnType("numeric(5,2)")
            .HasPrecision(5, 2)
            .IsRequired();
        builder.Property(x => x.TotalFee)
            .HasColumnName("total_fee")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.TotalDiscount)
            .HasColumnName("total_discount")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.TotalPayable)
            .HasColumnName("total_payable")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        // Required indexes: students(mobile), students(name).
        builder.HasIndex(x => x.Mobile)
            .HasDatabaseName("ix_students_mobile");
        builder.HasIndex(x => x.Name)
            .HasDatabaseName("ix_students_name");
        builder.HasIndex(x => x.BranchId)
            .HasDatabaseName("ix_students_branch_id");
        builder.HasIndex(x => x.ProgramId)
            .HasDatabaseName("ix_students_program_id");

        builder.HasOne(x => x.Branch)
            .WithMany(x => x.Students)
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Program)
            .WithMany(x => x.Students)
            .HasForeignKey(x => x.ProgramId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.StudentCourses)
            .WithOne(x => x.Student)
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.StudentCourses)
            .HasField("_studentCourses")
            .UsePropertyAccessMode(PropertyAccessMode.PreferField);

        builder.HasMany(x => x.Payments)
            .WithOne(x => x.Student)
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
