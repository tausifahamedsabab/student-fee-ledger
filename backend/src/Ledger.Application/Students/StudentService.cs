using Ledger.Application.Common;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Models;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.Application.Students;

public sealed class StudentService : IStudentService
{
    private readonly IStudentRepository _students;
    private readonly IPaymentRepository _payments;

    public StudentService(IStudentRepository students, IPaymentRepository payments)
    {
        _students = students ?? throw new ArgumentNullException(nameof(students));
        _payments = payments ?? throw new ArgumentNullException(nameof(payments));
    }

    public async Task<PagedResult<StudentListItemDto>> SearchAsync(
        Guid? branchId = null,
        Guid? programId = null,
        string? searchTerm = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string[]>();
        if (page.HasValue && page.Value < 1)
        {
            errors["page"] = ["Page must be greater than or equal to 1."];
        }

        if (pageSize.HasValue && (pageSize.Value < 1 || pageSize.Value > Pagination.MaxPageSize))
        {
            errors["pageSize"] = [$"Page size must be between 1 and {Pagination.MaxPageSize}."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var paging = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _students.SearchListAsync(
            branchId, programId, searchTerm, paging.Skip, paging.Take, cancellationToken);
        return new PagedResult<StudentListItemDto>(items, totalCount, paging.Page, paging.PageSize);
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
        var netPaid = await _payments.GetNetPaidAmountByStudentAsync(id, cancellationToken);
        var history = await _payments.ListHistoryByStudentAsync(id, cancellationToken);
        return new StudentDetailsResult(student, netPaid, student.GetDueAmount(netPaid), history);
    }
}
