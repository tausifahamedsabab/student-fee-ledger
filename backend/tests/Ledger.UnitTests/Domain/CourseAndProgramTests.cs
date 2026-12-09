using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Domain;

public class CourseAndProgramTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Program_Create_RequiresNameAndUtcTimestamp()
    {
        var program = Program.Create("Class 6", Now);

        Assert.Equal("Class 6", program.Name);
        Assert.Equal(Now, program.CreatedAtUtc);
        Assert.Throws<ArgumentException>(() => Program.Create(" ", Now));
        Assert.Throws<ArgumentException>(() => Program.Create(
            "Class 6", new DateTimeOffset(2026, 1, 1, 6, 0, 0, TimeSpan.FromHours(6))));
    }

    [Fact]
    public void Course_Create_RejectsNegativeFee()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Course.Create(Guid.NewGuid(), "Math", -1));
    }

    [Fact]
    public void Course_Create_AllowsZeroFeeAndStoresLongAmount()
    {
        var programId = Guid.NewGuid();
        var course = Course.Create(programId, "Math", 0);

        Assert.Equal(programId, course.ProgramId);
        Assert.Equal(0L, course.FeeAmount);
        Assert.IsType<long>(course.FeeAmount);
    }

    [Fact]
    public void Course_ChangeFee_RejectsNegativeFee()
    {
        var course = Course.Create(Guid.NewGuid(), "Math", 1000);

        Assert.Throws<ArgumentOutOfRangeException>(() => course.ChangeFee(-5));
        Assert.Equal(1000L, course.FeeAmount);

        course.ChangeFee(1200);
        Assert.Equal(1200L, course.FeeAmount);
    }

    [Fact]
    public void Course_Create_RequiresProgramAndName()
    {
        Assert.Throws<ArgumentException>(() => Course.Create(Guid.Empty, "Math", 100L));
        Assert.Throws<ArgumentException>(() => Course.Create(Guid.NewGuid(), " ", 100L));
    }
}
