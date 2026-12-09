using Ledger.Application.Students;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record StudentResponse(
    Guid Id,
    string Name,
    string Mobile,
    Guid ProgramId,
    Guid BranchId,
    decimal DiscountPercent,
    long TotalFee,
    long TotalDiscount,
    long TotalPayable,
    DateTimeOffset CreatedAtUtc)
{
    public static StudentResponse From(Student student)
        => new(
            student.Id,
            student.Name,
            student.Mobile,
            student.ProgramId,
            student.BranchId,
            student.DiscountPercent,
            student.TotalFee,
            student.TotalDiscount,
            student.TotalPayable,
            student.CreatedAtUtc);
}

public sealed record StudentCourseResponse(
    Guid Id,
    Guid StudentId,
    Guid CourseId,
    string CourseName,
    long FeeAmount,
    long DiscountAmount,
    long PayableAmount)
{
    public static StudentCourseResponse From(StudentCourse studentCourse)
        => new(
            studentCourse.Id,
            studentCourse.StudentId,
            studentCourse.CourseId,
            studentCourse.CourseName,
            studentCourse.FeeAmount,
            studentCourse.DiscountAmount,
            studentCourse.PayableAmount);
}

public sealed record StudentDetailsResponse(
    StudentResponse Student,
    IReadOnlyList<StudentCourseResponse> Courses,
    long NetPaidAmount,
    long DueAmount)
{
    public static StudentDetailsResponse From(StudentDetailsResult details)
        => new(
            StudentResponse.From(details.Student),
            details.Student.StudentCourses.Select(StudentCourseResponse.From).ToList(),
            details.NetPaidAmount,
            details.DueAmount);
}
