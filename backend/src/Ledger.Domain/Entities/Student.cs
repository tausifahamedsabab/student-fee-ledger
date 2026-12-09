using Ledger.Domain.Common;
using Ledger.Domain.Services;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: students(id, name, mobile, program_id, branch_id,
/// discount_percent NUMERIC(5,2), total_fee, total_discount, total_payable,
/// created_at). Totals are admission-time snapshots equal to the sums of
/// the student's StudentCourse lines. Due is NOT stored — it is calculated
/// as TotalPayable − SUM(non-reversed payments) (see <see cref="GetDueAmount"/>).
/// </summary>
public class Student : Entity
{
    private readonly List<StudentCourse> _studentCourses = new();

    public string Name { get; private set; } = string.Empty;

    public string Mobile { get; private set; } = string.Empty;

    public Guid ProgramId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>Discount percentage 0–100 (decimal/NUMERIC(5,2), never floating-point).</summary>
    public decimal DiscountPercent { get; private set; }

    public long TotalFee { get; private set; }

    public long TotalDiscount { get; private set; }

    public long TotalPayable { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public virtual Branch Branch { get; private set; } = null!;

    public virtual Program Program { get; private set; } = null!;

    public IReadOnlyCollection<StudentCourse> StudentCourses => _studentCourses;

    public virtual ICollection<Payment> Payments { get; private set; } = new List<Payment>();

    private Student()
    {
    }

    public Student(
        Guid id,
        Guid branchId,
        Guid programId,
        string name,
        string mobile,
        decimal discountPercent,
        long totalFee,
        long totalDiscount,
        long totalPayable,
        DateTimeOffset createdAtUtc)
        : base(id)
    {
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        ProgramId = Guard.RequireNotEmptyGuid(programId, nameof(programId));
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
        Mobile = Guard.RequireRequiredString(mobile, nameof(mobile), 30);
        FeeCalculator.ValidateDiscountPercent(discountPercent);
        DiscountPercent = discountPercent;
        Guard.RequireGreaterThanOrEqualToZero(totalFee, nameof(totalFee));
        Guard.RequireGreaterThanOrEqualToZero(totalDiscount, nameof(totalDiscount));
        Guard.RequireGreaterThanOrEqualToZero(totalPayable, nameof(totalPayable));
        if (checked(totalFee - totalDiscount) != totalPayable)
        {
            throw new DomainException("Student total payable must equal total fee minus total discount.");
        }

        TotalFee = totalFee;
        TotalDiscount = totalDiscount;
        TotalPayable = totalPayable;
        CreatedAtUtc = Guard.RequireUtc(createdAtUtc, nameof(createdAtUtc));
    }

    /// <summary>
    /// Admission factory: snapshots each course's name/fee and computes the
    /// per-course discount (AwayFromZero) and student totals. All courses
    /// must belong to the student's program and appear at most once.
    /// </summary>
    public static Student Admit(
        Guid branchId,
        Guid programId,
        string name,
        string mobile,
        decimal discountPercent,
        IReadOnlyList<Course> courses,
        DateTimeOffset createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(courses);
        Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        Guard.RequireNotEmptyGuid(programId, nameof(programId));
        FeeCalculator.ValidateDiscountPercent(discountPercent);
        if (courses.Count == 0)
        {
            throw new DomainException("Admission requires at least one course.");
        }

        if (courses.Select(c => c.Id).Distinct().Count() != courses.Count)
        {
            throw new DomainException("A course can appear at most once per student.");
        }

        if (courses.Any(c => c.ProgramId != programId))
        {
            throw new DomainException("A course from another program cannot be admitted for this student.");
        }

        var studentId = Guid.NewGuid();
        var student = new Student(
            studentId, branchId, programId, name, mobile, discountPercent, 0L, 0L, 0L, createdAtUtc);

        // Total discount is computed on the summed fees (AwayFromZero) and
        // allocated across courses by largest remainder, so the per-course
        // discounts always sum exactly to the student total discount.
        var discounts = FeeCalculator.AllocateDiscounts(
            courses.Select(c => c.FeeAmount).ToList(),
            discountPercent);

        long totalFee = 0;
        long totalDiscount = 0;
        long totalPayable = 0;
        for (var i = 0; i < courses.Count; i++)
        {
            var course = courses[i];
            var line = new StudentCourse(
                Guid.NewGuid(),
                studentId,
                course.Id,
                course.Name,
                course.FeeAmount,
                discounts[i],
                checked(course.FeeAmount - discounts[i]));
            student._studentCourses.Add(line);
            totalFee = checked(totalFee + line.FeeAmount);
            totalDiscount = checked(totalDiscount + line.DiscountAmount);
            totalPayable = checked(totalPayable + line.PayableAmount);
        }

        student.TotalFee = totalFee;
        student.TotalDiscount = totalDiscount;
        student.TotalPayable = totalPayable;
        return student;
    }

    /// <summary>
    /// Due after net payments (payments minus reversals, supplied by the
    /// caller from the database inside the payment transaction).
    /// A negative result means the student holds a credit (overpaid).
    /// </summary>
    public long GetDueAmount(long netPaidAmount)
    {
        Guard.RequireGreaterThanOrEqualToZero(netPaidAmount, nameof(netPaidAmount));
        return checked(TotalPayable - netPaidAmount);
    }
}
