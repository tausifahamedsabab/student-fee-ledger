using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Domain;

public class BranchReceiptCounterTests
{
    [Fact]
    public void AllocateNext_ReturnsSequentialNumbersStartingAtOne()
    {
        var counter = BranchReceiptCounter.Create(Guid.NewGuid());

        Assert.Equal(1L, counter.AllocateNext());
        Assert.Equal(2L, counter.AllocateNext());
        Assert.Equal(3L, counter.AllocateNext());
        Assert.Equal(3L, counter.LastNumber);
    }

    [Fact]
    public void Counters_AreIndependent_PerBranch()
    {
        var counterA = BranchReceiptCounter.Create(Guid.NewGuid());
        var counterB = BranchReceiptCounter.Create(Guid.NewGuid());

        counterA.AllocateNext();
        counterA.AllocateNext();

        Assert.Equal(2L, counterA.LastNumber);
        Assert.Equal(0L, counterB.LastNumber);
        Assert.Equal(1L, counterB.AllocateNext());
    }

    [Fact]
    public void Create_RejectsEmptyBranchIdAndNegativeLastNumber()
    {
        Assert.Throws<ArgumentException>(() => BranchReceiptCounter.Create(Guid.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new BranchReceiptCounter(Guid.NewGuid(), -1L));
    }

    [Fact]
    public void AllocateNext_ThrowsOnOverflow_InsteadOfWrapping()
    {
        var counter = new BranchReceiptCounter(Guid.NewGuid(), long.MaxValue);

        Assert.Throws<OverflowException>(() => counter.AllocateNext());
        Assert.Equal(long.MaxValue, counter.LastNumber);
    }
}
