using Ledger.Application.Caching;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Courses;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class CourseServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
            => action(cancellationToken);
    }

    private sealed class FakeCourseRepository : ICourseRepository
    {
        public Dictionary<Guid, Course> Courses { get; } = new();

        public Task<Course?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Courses.TryGetValue(id, out var c) ? c : null);

        public Task AddAsync(Course course, CancellationToken cancellationToken = default)
        {
            Courses[course.Id] = course;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Course> Items, int TotalCount)> ListAsync(
            Guid? programId, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Course>, int)>((
                Courses.Values.Where(c => programId == null || c.ProgramId == programId).ToList(),
                Courses.Count));
    }

    private sealed class FakeProgramRepository : IProgramRepository
    {
        public Dictionary<Guid, Program> Programs { get; } = new();

        public Task<Program?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Programs.TryGetValue(id, out var p) ? p : null);

        public Task AddAsync(Program program, CancellationToken cancellationToken = default)
        {
            Programs[program.Id] = program;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Program> Items, int TotalCount)> ListAsync(
            int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Program>, int)>((
                Programs.Values.ToList(), Programs.Count));
    }

    private sealed class FakeCacheService : ICacheService
    {
        public List<string> RemovedKeys { get; } = new();

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
            => Task.FromResult<T?>(default);

        public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            RemovedKeys.Add(key);
            return Task.CompletedTask;
        }
    }

    private sealed class Fixture
    {
        public FakeCourseRepository Courses { get; } = new();
        public FakeProgramRepository Programs { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeCacheService Cache { get; } = new();
        public CourseService Service { get; }
        public Program Program { get; }

        public Fixture()
        {
            Program = Program.Create("Class 6", Now);
            Programs.Programs[Program.Id] = Program;
            Service = new CourseService(
                Courses, Programs, UnitOfWork,
                new CreateCourseRequestValidator(), new UpdateCourseFeeRequestValidator(), Cache);
        }

        public Course AddCourse(long fee = 1000L)
        {
            var course = Course.Create(Program.Id, "Mathematics", fee);
            Courses.Courses[course.Id] = course;
            return course;
        }
    }

    [Fact]
    public async Task UpdateFee_ChangesCurrentFee_AndInvalidatesProgramsCache()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);

        var updated = await fixture.Service.UpdateFeeAsync(course.Id, new UpdateCourseFeeRequest(2500L));

        Assert.Equal(2500L, updated.FeeAmount);
        Assert.Equal(2500L, fixture.Courses.Courses[course.Id].FeeAmount);
        Assert.Contains(CacheKeys.ProgramsAll, fixture.Cache.RemovedKeys);
    }

    [Fact]
    public async Task UpdateFee_ZeroOrNegative_IsRejected_AndCacheUntouched()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);

        await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.UpdateFeeAsync(course.Id, new UpdateCourseFeeRequest(0L)));
        await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.UpdateFeeAsync(course.Id, new UpdateCourseFeeRequest(-10L)));

        Assert.Equal(1000L, course.FeeAmount);
        Assert.Empty(fixture.Cache.RemovedKeys);
    }

    [Fact]
    public async Task UpdateFee_MissingCourse_ThrowsNotFound()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<NotFoundException>(
            () => fixture.Service.UpdateFeeAsync(Guid.NewGuid(), new UpdateCourseFeeRequest(500L)));
        Assert.Empty(fixture.Cache.RemovedKeys);
    }

    [Fact]
    public async Task UpdateFee_DoesNotTouchStudentSnapshots()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);
        var student = Student.Admit(
            Guid.NewGuid(), fixture.Program.Id, "Karim", "01812345678", 10m, [course], Now);
        var snapshot = Assert.Single(student.StudentCourses);

        await fixture.Service.UpdateFeeAsync(course.Id, new UpdateCourseFeeRequest(9999L));

        // Snapshot is a separate immutable row: fee/name/payable unchanged.
        Assert.Equal(1000L, snapshot.FeeAmount);
        Assert.Equal(100L, snapshot.DiscountAmount);
        Assert.Equal(900L, snapshot.PayableAmount);
        Assert.Equal(1000L, student.TotalFee);
        Assert.Equal(900L, student.TotalPayable);
    }

    [Fact]
    public async Task Create_NegativeFee_IsRejected()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.CreateAsync(
            new CreateCourseRequest(fixture.Program.Id, "Bad", -1L)));
        Assert.Empty(fixture.Courses.Courses);
    }
}
