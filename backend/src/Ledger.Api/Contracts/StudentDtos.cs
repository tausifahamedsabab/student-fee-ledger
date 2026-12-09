using Ledger.Application.Students;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record StudentResponse(
    Guid Id,
    Guid BranchId,
    string FullName,
    string? StudentCode,
    string? Phone,
    string? Email,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static StudentResponse From(Student student)
        => new(
            student.Id,
            student.BranchId,
            student.FullName,
            student.StudentCode,
            student.Phone,
            student.Email,
            student.IsActive,
            student.CreatedAtUtc,
            student.UpdatedAtUtc);
}

public sealed record StudentDetailsResponse(
    StudentResponse Student,
    IReadOnlyList<EnrollmentResponse> Enrollments)
{
    public static StudentDetailsResponse From(StudentDetailsResult details)
        => new(
            StudentResponse.From(details.Student),
            details.Enrollments
                .Select(balance => EnrollmentResponse.From(balance.Enrollment, balance.NetPaidAmount))
                .ToList());
}
