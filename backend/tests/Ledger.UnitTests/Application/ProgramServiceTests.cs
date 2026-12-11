using Ledger.Application.Caching;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Programs;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class ProgramServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
            => await action(cancellationToken);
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
        public Dictionary<string, object?> Store { get; } = new();
        public List<string> RemovedKeys { get; } = new();

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(Store.TryGetValue(key, out var value) ? (T?)value : default);

        public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
        {
            Store[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            RemovedKeys.Add(key);
            Store.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class Fixture
    {
        public FakeProgramRepository Programs { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeCacheService Cache { get; } = new();
        public ProgramService Service { get; }

        public Fixture()
        {
            Service = new ProgramService(Programs, UnitOfWork, new FakeClock(), new CreateProgramRequestValidator(), Cache);
        }
    }

    [Fact]
    public async Task Create_WithMultipleCourses_CreatesProgramAndCourses_AndInvalidatesCache()
    {
        var fixture = new Fixture();

        var program = await fixture.Service.CreateAsync(new CreateProgramRequest("Class 6", [
            new CreateProgramCourseRequest("Mathematics", 2500L),
            new CreateProgramCourseRequest("Science", 1500L),
        ]));

        Assert.Equal("Class 6", program.Name);
        Assert.Equal(2, program.Courses.Count);
        Assert.Contains(program.Courses, c => c.Name == "Mathematics" && c.FeeAmount == 2500L && c.ProgramId == program.Id);
        Assert.Contains(program.Courses, c => c.Name == "Science" && c.FeeAmount == 1500L);
        Assert.Single(fixture.Programs.Programs);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCallCount);
        Assert.Contains(CacheKeys.ProgramsAll, fixture.Cache.RemovedKeys);
    }

    [Fact]
    public async Task Create_EmptyCourseList_IsRejected()
    {
        var fixture = new Fixture();

        var error = await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.CreateAsync(
            new CreateProgramRequest("Class 6", [])));

        Assert.True(error.Errors.ContainsKey("courses"));
        Assert.Empty(fixture.Programs.Programs);
        Assert.Empty(fixture.Cache.RemovedKeys);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-500)]
    public async Task Create_ZeroOrNegativeFee_IsRejected(long fee)
    {
        var fixture = new Fixture();

        var error = await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.CreateAsync(
            new CreateProgramRequest("Class 6", [new CreateProgramCourseRequest("Mathematics", fee)])));

        Assert.Contains(error.Errors.Keys, k => k.StartsWith("courses", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(fixture.Programs.Programs);
        Assert.Empty(fixture.Cache.RemovedKeys);
    }

    [Fact]
    public async Task Create_BlankProgramOrCourseName_IsRejected()
    {
        var fixture = new Fixture();

        var programNameError = await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.CreateAsync(
            new CreateProgramRequest(" ", [new CreateProgramCourseRequest("Mathematics", 100L)])));
        Assert.True(programNameError.Errors.ContainsKey("name"));

        var courseNameError = await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.CreateAsync(
            new CreateProgramRequest("Class 6", [new CreateProgramCourseRequest(" ", 100L)])));
        Assert.Contains(courseNameError.Errors.Keys, k => k.StartsWith("courses", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task List_IncludesCoursesWithCurrentFees()
    {
        var fixture = new Fixture();
        var program = Program.Create("Class 6", Now);
        program.Courses.Add(Course.Create(program.Id, "Mathematics", 2500L));
        program.Courses.Add(Course.Create(program.Id, "Science", 1500L));
        fixture.Programs.Programs[program.Id] = program;

        var result = await fixture.Service.ListAsync(page: 1, pageSize: 20);

        var dto = Assert.Single(result.Items);
        Assert.Equal("Class 6", dto.Name);
        Assert.Equal(2, dto.Courses.Count);
        Assert.Contains(dto.Courses, c => c.Name == "Mathematics" && c.FeeAmount == 2500L);
        Assert.Contains(dto.Courses, c => c.Name == "Science" && c.FeeAmount == 1500L);
    }

    [Fact]
    public async Task List_IsActiveFilter_ReturnsOnlyMatchingPrograms()
    {
        var fixture = new Fixture();
        var active = Program.Create("Active Program", Now);
        var archived = Program.Create("Archived Program", Now);
        archived.SetActive(false);
        fixture.Programs.Programs[active.Id] = active;
        fixture.Programs.Programs[archived.Id] = archived;

        var all = await fixture.Service.ListAsync(page: 1, pageSize: 20);
        Assert.Equal(2, all.TotalCount);

        var activeOnly = await fixture.Service.ListAsync(page: 1, pageSize: 20, isActive: true);
        Assert.Equal(active.Id, Assert.Single(activeOnly.Items).Id);
        Assert.True(activeOnly.Items[0].IsActive);

        var archivedOnly = await fixture.Service.ListAsync(page: 1, pageSize: 20, isActive: false);
        Assert.Equal(archived.Id, Assert.Single(archivedOnly.Items).Id);
        Assert.False(archivedOnly.Items[0].IsActive);
    }

    [Fact]
    public async Task SetActive_ArchivesAndRestores_AndInvalidatesCache()
    {
        var fixture = new Fixture();
        var program = Program.Create("Class 6", Now);
        fixture.Programs.Programs[program.Id] = program;

        var archived = await fixture.Service.SetActiveAsync(program.Id, false);
        Assert.False(archived.IsActive);
        Assert.False(fixture.Programs.Programs[program.Id].IsActive);
        Assert.Contains(CacheKeys.ProgramsAll, fixture.Cache.RemovedKeys);

        var restored = await fixture.Service.SetActiveAsync(program.Id, true);
        Assert.True(restored.IsActive);
        Assert.True(fixture.Programs.Programs[program.Id].IsActive);
    }

    [Fact]
    public async Task SetActive_UnknownProgram_ThrowsNotFound()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<NotFoundException>(
            () => fixture.Service.SetActiveAsync(Guid.NewGuid(), false));
        Assert.Empty(fixture.Cache.RemovedKeys);
    }
}
