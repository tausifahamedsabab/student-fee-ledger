using Ledger.Application.Common;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Models;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.Application.Students;

public sealed class StudentService : IStudentService
{
    private readonly IStudentRepository _students;
    private readonly IEnrollmentRepository _enrollments;
    private readonly IPaymentRepository _payments;

    public StudentService(
        IStudentRepository students,
        IEnrollmentRepository enrollments,
        IPaymentRepository payments)
    {
        _students = students ?? throw new ArgumentNullException(nameof(students));
        _enrollments = enrollments ?? throw new ArgumentNullException(nameof(enrollments));
        _payments = payments ?? throw new ArgumentNullException(nameof(payments));
    }

    public async Task<PagedResult<Student>> SearchAsync(
        Guid? branchId = null,
        string? searchTerm = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _students.SearchAsync(branchId, searchTerm, paging.Skip, paging.Take, cancellationToken);
        return new PagedResult<Student>(items, totalCount, paging.Page, paging.PageSize);
    }

    public async Task<Student> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw ValidationException.Single("id", "A non-empty student id is required.");
        }

        return await _students.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Student", id);
    }

    public async Task<StudentDetailsResult> GetDetailsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var student = await GetAsync(id, cancellationToken);
        var enrollments = await _enrollments.ListByStudentAsync(id, cancellationToken);

        var balances = new List<EnrollmentBalanceResult>(enrollments.Count);
        foreach (var enrollment in enrollments)
        {
            var netPaid = await _payments.GetNetPaidAmountAsync(enrollment.Id, cancellationToken);
            balances.Add(new EnrollmentBalanceResult(
                enrollment,
                netPaid,
                enrollment.GetOutstandingAmount(netPaid)));
        }

        return new StudentDetailsResult(student, balances);
    }
}
