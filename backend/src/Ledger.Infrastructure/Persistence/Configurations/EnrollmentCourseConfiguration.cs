using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class EnrollmentCourseConfiguration : IEntityTypeConfiguration<EnrollmentCourse>
{
    public void Configure(EntityTypeBuilder<EnrollmentCourse> builder)
    {
        builder.ToTable("enrollment_courses", t =>
            t.HasCheckConstraint("ck_enrollment_courses_fee_amount", "\"fee_amount\" >= 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.EnrollmentId)
            .HasColumnName("enrollment_id")
            .IsRequired();
        builder.Property(x => x.CourseId)
            .HasColumnName("course_id")
            .IsRequired();
        // Snapshotted fee in whole Taka: bigint (long).
        builder.Property(x => x.FeeAmount)
            .HasColumnName("fee_amount")
            .HasColumnType("bigint")
            .IsRequired();

        // A course may appear at most once per enrollment (in addition to
        // the domain-level duplicate check).
        builder.HasIndex(x => new { x.EnrollmentId, x.CourseId })
            .IsUnique()
            .HasDatabaseName("ux_enrollment_courses_enrollment_course");
        builder.HasIndex(x => x.CourseId)
            .HasDatabaseName("ix_enrollment_courses_course_id");

        builder.HasOne(x => x.Enrollment)
            .WithMany(x => x.EnrollmentCourses)
            .HasForeignKey(x => x.EnrollmentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Course)
            .WithMany(x => x.EnrollmentCourses)
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
