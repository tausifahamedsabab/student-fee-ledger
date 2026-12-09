using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> builder)
    {
        builder.ToTable("courses", t =>
            t.HasCheckConstraint("ck_courses_fee", "\"fee\" >= 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.ProgramId)
            .HasColumnName("program_id")
            .IsRequired();
        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasMaxLength(200)
            .IsRequired();
        // Required schema: fee BIGINT (whole Taka, column name `fee`).
        builder.Property(x => x.FeeAmount)
            .HasColumnName("fee")
            .HasColumnType("bigint")
            .IsRequired();

        builder.HasIndex(x => x.ProgramId)
            .HasDatabaseName("ix_courses_program_id");

        builder.HasOne(x => x.Program)
            .WithMany(x => x.Courses)
            .HasForeignKey(x => x.ProgramId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.StudentCourses)
            .WithOne(x => x.Course)
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
