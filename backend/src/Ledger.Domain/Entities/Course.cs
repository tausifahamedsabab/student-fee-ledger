using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// A course offered by a branch. <see cref="FeeAmount"/> is whole Taka
/// (<see cref="long"/>). Enrollments snapshot the fee at enrollment time,
/// so later fee changes here do not affect existing enrollments.
/// </summary>
public class Course : Entity
{
    public Guid BranchId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Course code, unique within its branch (enforced in the database).</summary>
    public string Code { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Current fee in whole Taka. Never negative.</summary>
    public long FeeAmount { get; private set; }

    public int? DurationMonths { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public virtual Branch Branch { get; private set; } = null!;

    public virtual ICollection<EnrollmentCourse> EnrollmentCourses { get; private set; } = new List<EnrollmentCourse>();

    private Course()
    {
    }

    public Course(
        Guid id,
        Guid branchId,
        string name,
        string code,
        long feeAmount,
        DateTimeOffset createdAtUtc,
        string? description = null,
        int? durationMonths = null)
        : base(id)
    {
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
        Code = Guard.RequireRequiredString(code, nameof(code), 50).ToUpperInvariant();
        Description = Guard.OptionalString(description, nameof(description), 1000);
        Guard.RequireGreaterThanOrEqualToZero(feeAmount, nameof(feeAmount));
        FeeAmount = feeAmount;
        if (durationMonths is not null && durationMonths <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationMonths), "Duration must be positive when provided.");
        }

        DurationMonths = durationMonths;
        Guard.RequireUtc(createdAtUtc, nameof(createdAtUtc));
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
        IsActive = true;
    }

    public static Course Create(
        Guid branchId,
        string name,
        string code,
        long feeAmount,
        DateTimeOffset createdAtUtc,
        string? description = null,
        int? durationMonths = null)
        => new(Guid.NewGuid(), branchId, name, code, feeAmount, createdAtUtc, description, durationMonths);

    public void ChangeFee(long feeAmount, DateTimeOffset updatedAtUtc)
    {
        Guard.RequireGreaterThanOrEqualToZero(feeAmount, nameof(feeAmount));
        FeeAmount = feeAmount;
        UpdatedAtUtc = Guard.RequireUtc(updatedAtUtc, nameof(updatedAtUtc));
    }

    public void Deactivate(DateTimeOffset updatedAtUtc)
    {
        IsActive = false;
        UpdatedAtUtc = Guard.RequireUtc(updatedAtUtc, nameof(updatedAtUtc));
    }

    public void Activate(DateTimeOffset updatedAtUtc)
    {
        IsActive = true;
        UpdatedAtUtc = Guard.RequireUtc(updatedAtUtc, nameof(updatedAtUtc));
    }
}
