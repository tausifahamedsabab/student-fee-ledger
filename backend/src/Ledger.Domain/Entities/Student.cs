using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

public class Student : Entity
{
    public Guid BranchId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    /// <summary>Optional branch-local student code; unique within the branch when present.</summary>
    public string? StudentCode { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public virtual Branch Branch { get; private set; } = null!;

    public virtual ICollection<Enrollment> Enrollments { get; private set; } = new List<Enrollment>();

    private Student()
    {
    }

    public Student(
        Guid id,
        Guid branchId,
        string fullName,
        DateTimeOffset createdAtUtc,
        string? studentCode = null,
        string? phone = null,
        string? email = null)
        : base(id)
    {
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        FullName = Guard.RequireRequiredString(fullName, nameof(fullName), 200);
        StudentCode = Guard.OptionalString(studentCode, nameof(studentCode), 50);
        Phone = Guard.OptionalString(phone, nameof(phone), 30);
        Email = ValidateEmail(email);
        Guard.RequireUtc(createdAtUtc, nameof(createdAtUtc));
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
        IsActive = true;
    }

    public static Student Create(
        Guid branchId,
        string fullName,
        DateTimeOffset createdAtUtc,
        string? studentCode = null,
        string? phone = null,
        string? email = null)
        => new(Guid.NewGuid(), branchId, fullName, createdAtUtc, studentCode, phone, email);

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

    public void UpdateContact(string? phone, string? email, DateTimeOffset updatedAtUtc)
    {
        Phone = Guard.OptionalString(phone, nameof(phone), 30);
        Email = ValidateEmail(email);
        UpdatedAtUtc = Guard.RequireUtc(updatedAtUtc, nameof(updatedAtUtc));
    }

    private static string? ValidateEmail(string? email)
    {
        var value = Guard.OptionalString(email, nameof(email), 256);
        if (value is not null && !value.Contains('@'))
        {
            throw new ArgumentException("Email must contain '@'.", nameof(email));
        }

        return value;
    }
}
