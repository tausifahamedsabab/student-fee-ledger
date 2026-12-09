using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: courses(id, program_id, name, fee BIGINT).
/// <see cref="FeeAmount"/> is whole Taka; admission snapshots it into
/// StudentCourse rows, so later fee changes never affect admitted students.
/// </summary>
public class Course : Entity
{
    public Guid ProgramId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Current fee in whole Taka (database column `fee`). Never negative.</summary>
    public long FeeAmount { get; private set; }

    public virtual Program Program { get; private set; } = null!;

    public virtual ICollection<StudentCourse> StudentCourses { get; private set; } = new List<StudentCourse>();

    private Course()
    {
    }

    public Course(Guid id, Guid programId, string name, long feeAmount)
        : base(id)
    {
        ProgramId = Guard.RequireNotEmptyGuid(programId, nameof(programId));
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
        Guard.RequireGreaterThanOrEqualToZero(feeAmount, nameof(feeAmount));
        FeeAmount = feeAmount;
    }

    public static Course Create(Guid programId, string name, long feeAmount)
        => new(Guid.NewGuid(), programId, name, feeAmount);

    public void ChangeFee(long feeAmount)
    {
        Guard.RequireGreaterThanOrEqualToZero(feeAmount, nameof(feeAmount));
        FeeAmount = feeAmount;
    }

    public void Rename(string name)
    {
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
    }
}
