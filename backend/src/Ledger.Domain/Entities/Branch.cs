using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

public class Branch : Entity
{
    public string Name { get; private set; } = string.Empty;

    /// <summary>Short branch code, unique across branches (enforced in the database).</summary>
    public string Code { get; private set; } = string.Empty;

    public string? Address { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public virtual BranchReceiptCounter? ReceiptCounter { get; private set; }

    public virtual ICollection<Student> Students { get; private set; } = new List<Student>();

    public virtual ICollection<Course> Courses { get; private set; } = new List<Course>();

    public virtual ICollection<Enrollment> Enrollments { get; private set; } = new List<Enrollment>();

    public virtual ICollection<Payment> Payments { get; private set; } = new List<Payment>();

    private Branch()
    {
    }

    public Branch(Guid id, string name, string code, DateTimeOffset createdAtUtc, string? address = null)
        : base(id)
    {
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
        Code = Guard.RequireRequiredString(code, nameof(code), 50).ToUpperInvariant();
        Address = Guard.OptionalString(address, nameof(address), 500);
        Guard.RequireUtc(createdAtUtc, nameof(createdAtUtc));
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
        IsActive = true;
    }

    public static Branch Create(string name, string code, DateTimeOffset createdAtUtc, string? address = null)
        => new(Guid.NewGuid(), name, code, createdAtUtc, address);

    public void Rename(string name, DateTimeOffset updatedAtUtc)
    {
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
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
