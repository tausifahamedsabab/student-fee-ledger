using Ledger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ledger.Infrastructure.Persistence.Configurations;

public sealed class StudentCourseConfiguration : IEntityTypeConfiguration<StudentCourse>
{
    public void Configure(EntityTypeBuilder<StudentCourse> builder)
    {
        builder.ToTable("student_courses", t =>
        {
            t.HasCheckConstraint("ck_student_courses_fee", "\"fee\" >= 0");
            t.HasCheckConstraint("ck_student_courses_discount", "\"discount\" >= 0");
            t.HasCheckConstraint("ck_student_courses_payable", "\"payable\" >= 0");
            t.HasCheckConstraint("ck_student_courses_payable_eq_fee_minus_discount",
                "\"payable\" = \"fee\" - \"discount\"");
        });
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(x => x.StudentId)
            .HasColumnName("student_id")
            .IsRequired();
        builder.Property(x => x.CourseId)
            .HasColumnName("course_id")
            .IsRequired();
        builder.Property(x => x.CourseName)
            .HasColumnName("course_name")
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.FeeAmount)
            .HasColumnName("fee")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.DiscountAmount)
            .HasColumnName("discount")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(x => x.PayableAmount)
            .HasColumnName("payable")
            .HasColumnType("bigint")
            .IsRequired();

        builder.HasIndex(x => new { x.StudentId, x.CourseId })
            .IsUnique()
            .HasDatabaseName("ux_student_courses_student_course");
        builder.HasIndex(x => x.CourseId)
            .HasDatabaseName("ix_student_courses_course_id");

        builder.HasOne(x => x.Student)
            .WithMany(x => x.StudentCourses)
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Course)
            .WithMany(x => x.StudentCourses)
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
