using Ledger.Application.Common;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Common.Models;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.Application.Courses;

public sealed class CourseService : ICourseService
{
    private readonly ICourseRepository _courses;
    private readonly IBranchRepository _branches;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public CourseService(
        ICourseRepository courses,
        IBranchRepository branches,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _courses = courses ?? throw new ArgumentNullException(nameof(courses));
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<Course> CreateAsync(CreateCourseRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.BranchId == Guid.Empty)
        {
            throw ValidationException.Single("branchId", "BranchId is required.");
        }

        if (await _branches.GetByIdAsync(request.BranchId, cancellationToken) is null)
        {
            throw new NotFoundException("Branch", request.BranchId);
        }

        var course = Course.Create(
            request.BranchId,
            request.Name,
            request.Code,
            request.FeeAmount,
            _clock.UtcNow,
            request.Description,
            request.DurationMonths);

        await _courses.AddAsync(course, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return course;
    }

    public async Task<PagedResult<Course>> ListAsync(
        Guid? branchId = null,
        bool? activeOnly = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _courses.ListAsync(branchId, activeOnly, paging.Skip, paging.Take, cancellationToken);
        return new PagedResult<Course>(items, totalCount, paging.Page, paging.PageSize);
    }

    public async Task<Course> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw ValidationException.Single("id", "A non-empty course id is required.");
        }

        return await _courses.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Course", id);
    }
}
