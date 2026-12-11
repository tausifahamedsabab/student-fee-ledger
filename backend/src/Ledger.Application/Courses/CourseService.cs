using FluentValidation;
using AppValidationException = Ledger.Application.Common.Exceptions.ValidationException;
using Ledger.Application.Caching;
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
    private readonly IValidator<CreateCourseRequest> _createValidator;
    private readonly IValidator<UpdateCourseFeeRequest> _updateFeeValidator;
    private readonly ICacheService _cache;

    public CourseService(
        ICourseRepository courses,
        IProgramRepository programs,
        IUnitOfWork unitOfWork,
        IValidator<CreateCourseRequest> createValidator,
        IValidator<UpdateCourseFeeRequest> updateFeeValidator,
        ICacheService cache)
    {
        _courses = courses ?? throw new ArgumentNullException(nameof(courses));
        _programs = programs ?? throw new ArgumentNullException(nameof(programs));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _createValidator = createValidator ?? throw new ArgumentNullException(nameof(createValidator));
        _updateFeeValidator = updateFeeValidator ?? throw new ArgumentNullException(nameof(updateFeeValidator));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    }

    public async Task<Course> CreateAsync(CreateCourseRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validation = await _createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFailures(validation.Errors);
        }

        var program = await _programs.GetByIdAsync(request.ProgramId, cancellationToken)
            ?? throw new NotFoundException("Program", request.ProgramId);

        if (!program.IsActive)
        {
            throw AppValidationException.Single(
                "programId", "Cannot add a course to an archived program.");
        }

        var course = Course.Create(request.ProgramId, request.Name, request.FeeAmount);
        await _courses.AddAsync(course, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // A new course appears in the cached programs list.
        await _cache.RemoveAsync(CacheKeys.ProgramsAll, cancellationToken);
        return course;
    }

    public async Task<Course> UpdateFeeAsync(Guid id, UpdateCourseFeeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validation = await _updateFeeValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFailures(validation.Errors);
        }

        var course = await _courses.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Course", id);

        // Updates only the current fee; student_courses snapshots are
        // separate rows and are never touched.
        course.ChangeFee(request.FeeAmount);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _cache.RemoveAsync(CacheKeys.ProgramsAll, cancellationToken);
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
            throw AppValidationException.Single("id", "A non-empty course id is required.");
        }

        return await _courses.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Course", id);
    }
}
