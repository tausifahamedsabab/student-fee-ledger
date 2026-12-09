using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Domain;

public class BranchReceiptCounterTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AllocateNext_ReturnsSequentialNumbersStartingAtOne()
    {
        var counter = BranchReceiptCounter.Create(Guid.NewGuid(), Now);

        Assert.Equal(1L, counter.AllocateNext());
        Assert.Equal(2L, counter.AllocateNext());
        Assert.Equal(3L, counter.AllocateNext());
        Assert.Equal(3L, counter.LastReceiptNumber);
    }

    [Fact]
    public void Counters_AreIndependent_PerBranch()
    {
        var counterA = BranchReceiptCounter.Create(Guid.NewGuid(), Now);
        var counterB = BranchReceiptCounter.Create(Guid.NewGuid(), Now);

        counterA.AllocateNext();
        counterA.AllocateNext();

        Assert.Equal(2L, counterA.LastReceiptNumber);
        Assert.Equal(0L, counterB.LastReceiptNumber);
        Assert.Equal(1L, counterB.AllocateNext());
    }

    [Fact]
    public void Create_RejectsEmptyBranchIdAndNegativeLastNumber()
    {
        Assert.Throws<ArgumentException>(() => BranchReceiptCounter.Create(Guid.Empty, Now));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new BranchReceiptCounter(Guid.NewGuid(), -1L, Now, Now));
    }

    [Fact]
    public void AllocateNext_ThrowsOnOverflow_InsteadOfWrapping()
    {
        var counter = new BranchReceiptCounter(Guid.NewGuid(), long.MaxValue, Now, Now);

        Assert.Throws<OverflowException>(() => counter.AllocateNext());
        Assert.Equal(long.MaxValue, counter.LastReceiptNumber);
    }
}
