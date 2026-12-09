using Ledger.Domain.Common;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Domain;

public class BranchAndStudentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Branch_Create_TrimsCode()
    {
        var branch = Branch.Create("  Dhaka Main  ", " 123 ");

        Assert.Equal("Dhaka Main", branch.Name);
        Assert.Equal("123", branch.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Branch_Create_RequiresName(string? name)
    {
        Assert.Throws<ArgumentException>(() => Branch.Create(name!, "123"));
    }

    [Theory]
    [InlineData("12")]    // too short
    [InlineData("1234")]  // too long
    [InlineData("12A")]   // letter
    [InlineData("ABC")]   // letters
    [InlineData("1 3")]   // space inside
    [InlineData("ab1")]   // lowercase letters
    public void Branch_Create_RequiresExactlyThreeNumericDigits(string code)
    {
        Assert.Throws<ArgumentException>(() => Branch.Create("Dhaka", code));
    }

    [Fact]
    public void Branch_Create_RequiresNonEmptyId()
    {
        Assert.Throws<ArgumentException>(() => new Branch(Guid.Empty, "Dhaka", "123"));
    }

    [Fact]
    public void Student_Admit_ComputesPerCourseSnapshotsAndTotals()
    {
        var branchId = Guid.NewGuid();
        var programId = Guid.NewGuid();
        var c1 = Course.Create(programId, "Mathematics", 1000L);
        var c2 = Course.Create(programId, "Science", 250L);

        var student = Student.Admit(branchId, programId, " Ayesha Rahman ", " 01712345678 ", 5m, [c1, c2], Now);

        Assert.Equal("Ayesha Rahman", student.Name);
        Assert.Equal("01712345678", student.Mobile);
        Assert.Equal(1250L, student.TotalFee);
        // Per line: 1000*5%=50, 250*5%=12.5->13 (AwayFromZero). Totals: discount 63.
        Assert.Equal(63L, student.TotalDiscount);
        Assert.Equal(1187L, student.TotalPayable);
        Assert.Equal(2, student.StudentCourses.Count);
        Assert.Contains(student.StudentCourses, c => c.CourseId == c1.Id && c.CourseName == "Mathematics" && c.FeeAmount == 1000L && c.DiscountAmount == 50L && c.PayableAmount == 950L);
        Assert.Contains(student.StudentCourses, c => c.CourseId == c2.Id && c.DiscountAmount == 13L && c.PayableAmount == 237L);

        // Snapshot: later course fee/name changes never affect the student.
        c1.ChangeFee(9999L);
        c1.Rename("Advanced Mathematics");
        var line = student.StudentCourses.Single(c => c.CourseId == c1.Id);
        Assert.Equal(1000L, line.FeeAmount);
        Assert.Equal("Mathematics", line.CourseName);
        Assert.Equal(1250L, student.TotalFee);
    }

    [Fact]
    public void Student_Admit_RejectsEmptyDuplicateAndForeignProgramCourses()
    {
        var programId = Guid.NewGuid();
        var course = Course.Create(programId, "Math", 1000L);
        var foreign = Course.Create(Guid.NewGuid(), "Other", 1000L);

        Assert.Throws<DomainException>(() => Student.Admit(
            Guid.NewGuid(), programId, "Ayesha", "0171", 0m, [], Now));
        Assert.Throws<DomainException>(() => Student.Admit(
            Guid.NewGuid(), programId, "Ayesha", "0171", 0m, [course, course], Now));
        Assert.Throws<DomainException>(() => Student.Admit(
            Guid.NewGuid(), programId, "Ayesha", "0171", 0m, [foreign], Now));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("100.01")]
    public void Student_Admit_RejectsDiscountOutsideZeroTo100(string discountPercent)
    {
        var programId = Guid.NewGuid();
        var course = Course.Create(programId, "Math", 1000L);

        Assert.Throws<ArgumentOutOfRangeException>(() => Student.Admit(
            Guid.NewGuid(), programId, "Ayesha", "0171", decimal.Parse(discountPercent), [course], Now));
    }

    [Fact]
    public void Student_Admit_RequiresMobileAndName()
    {
        var programId = Guid.NewGuid();
        var course = Course.Create(programId, "Math", 1000L);

        Assert.Throws<ArgumentException>(() => Student.Admit(
            Guid.NewGuid(), programId, "  ", "0171", 0m, [course], Now));
        Assert.Throws<ArgumentException>(() => Student.Admit(
            Guid.NewGuid(), programId, "Ayesha", "  ", 0m, [course], Now));
    }

    [Fact]
    public void Student_GetDueAmount_UsesStoredPayableMinusNetPaid()
    {
        var programId = Guid.NewGuid();
        var course = Course.Create(programId, "Math", 1000L);
        var student = Student.Admit(Guid.NewGuid(), programId, "Karim", "0171", 10m, [course], Now);

        Assert.Equal(900L, student.TotalPayable);
        Assert.Equal(900L, student.GetDueAmount(0L));
        Assert.Equal(400L, student.GetDueAmount(500L));
        Assert.Equal(0L, student.GetDueAmount(900L));
        // Overpayment becomes a credit (negative due), never stored.
        Assert.Equal(-100L, student.GetDueAmount(1000L));
        Assert.Throws<ArgumentOutOfRangeException>(() => student.GetDueAmount(-1L));
    }
}
