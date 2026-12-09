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
    private readonly IProgramRepository _programs;
    private readonly IUnitOfWork _unitOfWork;

    public CourseService(
        ICourseRepository courses,
        IProgramRepository programs,
        IUnitOfWork unitOfWork)
    {
        _courses = courses ?? throw new ArgumentNullException(nameof(courses));
        _programs = programs ?? throw new ArgumentNullException(nameof(programs));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<Course> CreateAsync(CreateCourseRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ProgramId == Guid.Empty)
        {
            throw ValidationException.Single("programId", "ProgramId is required.");
        }

        if (await _programs.GetByIdAsync(request.ProgramId, cancellationToken) is null)
        {
            throw new NotFoundException("Program", request.ProgramId);
        }

        var course = Course.Create(request.ProgramId, request.Name, request.FeeAmount);
        await _courses.AddAsync(course, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return course;
    }

    public async Task<PagedResult<Course>> ListAsync(
        Guid? programId = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _courses.ListAsync(programId, paging.Skip, paging.Take, cancellationToken);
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
