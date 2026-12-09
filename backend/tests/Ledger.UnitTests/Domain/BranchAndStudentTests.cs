using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Domain;

public class BranchAndStudentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DhakaTime = new(2026, 1, 1, 6, 0, 0, TimeSpan.FromHours(6));

    [Fact]
    public void Branch_Create_TrimsNameAndUppercasesCode()
    {
        var branch = Branch.Create("  Dhaka Main  ", " dhk-1 ", Now);

        Assert.Equal("Dhaka Main", branch.Name);
        Assert.Equal("DHK-1", branch.Code);
        Assert.True(branch.IsActive);
        Assert.Equal(Now, branch.CreatedAtUtc);
        Assert.Equal(Now, branch.UpdatedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Branch_Create_RequiresName(string? name)
    {
        Assert.Throws<ArgumentException>(() => Branch.Create(name!, "DHK", Now));
    }

    [Fact]
    public void Branch_Create_RequiresNonEmptyId()
    {
        Assert.Throws<ArgumentException>(() => new Branch(Guid.Empty, "Dhaka", "DHK", Now));
    }

    [Fact]
    public void Branch_Create_RejectsNonUtcTimestamp()
    {
        Assert.Throws<ArgumentException>(() => Branch.Create("Dhaka", "DHK", DhakaTime));
    }

    [Fact]
    public void Branch_Deactivate_And_Activate_UpdateTimestamp()
    {
        var branch = Branch.Create("Dhaka", "DHK", Now);
        var later = Now.AddDays(1);

        branch.Deactivate(later);
        Assert.False(branch.IsActive);
        Assert.Equal(later, branch.UpdatedAtUtc);

        var evenLater = later.AddDays(1);
        branch.Activate(evenLater);
        Assert.True(branch.IsActive);
        Assert.Equal(evenLater, branch.UpdatedAtUtc);
    }

    [Fact]
    public void Student_Create_RequiresBranchAndName()
    {
        Assert.Throws<ArgumentException>(() => Student.Create(Guid.Empty, "Ayesha", Now));
        Assert.Throws<ArgumentException>(
            () => Student.Create(Guid.NewGuid(), "  ", Now));
    }

    [Fact]
    public void Student_Create_RejectsEmailWithoutAtSign()
    {
        Assert.Throws<ArgumentException>(
            () => Student.Create(Guid.NewGuid(), "Ayesha", Now, email: "not-an-email"));
    }

    [Fact]
    public void Student_Create_StoresOptionalFieldsAndTrims()
    {
        var branchId = Guid.NewGuid();
        var student = Student.Create(
            branchId, " Ayesha Rahman ", Now,
            studentCode: " S-001 ", phone: " +8801700000000 ", email: " ayesha@example.com ");

        Assert.Equal(branchId, student.BranchId);
        Assert.Equal("Ayesha Rahman", student.FullName);
        Assert.Equal("S-001", student.StudentCode);
        Assert.Equal("+8801700000000", student.Phone);
        Assert.Equal("ayesha@example.com", student.Email);
        Assert.True(student.IsActive);
    }
}
