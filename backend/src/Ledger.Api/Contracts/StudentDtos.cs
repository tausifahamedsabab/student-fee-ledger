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

/// <summary>
/// Student list row: superset of <see cref="StudentResponse"/> fields plus
/// program/branch names and SQL-computed money state (due is calculated,
/// never stored; reversed payments excluded from totalPaid).
/// </summary>
public sealed record StudentListItemResponse(
    Guid Id,
    string Name,
    string Mobile,
    Guid ProgramId,
    string ProgramName,
    Guid BranchId,
    string BranchName,
    decimal DiscountPercent,
    long TotalFee,
    long TotalDiscount,
    long TotalPayable,
    long TotalPaid,
    long Due,
    DateTimeOffset CreatedAtUtc)
{
    public static StudentListItemResponse From(StudentListItemDto item)
        => new(
            item.Id,
            item.Name,
            item.Mobile,
            item.ProgramId,
            item.ProgramName,
            item.BranchId,
            item.BranchName,
            item.DiscountPercent,
            item.TotalFee,
            item.TotalDiscount,
            item.TotalPayable,
            item.TotalPaid,
            item.Due,
            item.CreatedAtUtc);
}

/// <summary>One payment-history row (reversed payments included, with reason/timestamp).</summary>
public sealed record PaymentHistoryResponse(
    Guid Id,
    string ReceiptNo,
    long Amount,
    DateTimeOffset ReceivedAtUtc,
    Guid BranchId,
    string BranchName,
    bool IsReversed,
    string? ReversalReason,
    DateTimeOffset? ReversedAtUtc)
{
    public static PaymentHistoryResponse From(PaymentHistoryItem item)
        => new(
            item.Id,
            item.ReceiptNo,
            item.Amount,
            item.ReceivedAtUtc,
            item.BranchId,
            item.BranchName,
            item.IsReversed,
            item.ReversalReason,
            item.ReversedAtUtc);
}

public sealed record StudentDetailsResponse(
    StudentResponse Student,
    IReadOnlyList<StudentCourseResponse> Courses,
    long NetPaidAmount,
    long DueAmount,
    long TotalPaid,
    long Due,
    IReadOnlyList<PaymentHistoryResponse> Payments)
{
    public static StudentDetailsResponse From(StudentDetailsResult details)
        => new(
            StudentResponse.From(details.Student),
            details.Student.StudentCourses.Select(StudentCourseResponse.From).ToList(),
            details.NetPaidAmount,
            details.DueAmount,
            details.NetPaidAmount,
            details.DueAmount,
            details.Payments.Select(PaymentHistoryResponse.From).ToList());
}
