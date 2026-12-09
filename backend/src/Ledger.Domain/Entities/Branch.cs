using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: branches(id, name, code CHAR(3) UNIQUE).
/// The code is exactly three characters (stored uppercase) and also forms
/// part of every receipt number issued for the branch (3 + 7 digits).
/// </summary>
public class Branch : Entity
{
    public string Name { get; private set; } = string.Empty;

    /// <summary>Exactly 3 characters; unique across branches (database CHAR(3) UNIQUE).</summary>
    public string Code { get; private set; } = string.Empty;

    public virtual BranchReceiptCounter? ReceiptCounter { get; private set; }

    public virtual ICollection<Student> Students { get; private set; } = new List<Student>();

    public virtual ICollection<Payment> Payments { get; private set; } = new List<Payment>();

    private Branch()
    {
    }

    public Branch(Guid id, string name, string code)
        : base(id)
    {
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
        Code = Guard.RequireFixedLengthString(code, nameof(code), 3).ToUpperInvariant();
        if (!Code.All(ch => ch is >= '0' and <= '9'))
        {
            throw new ArgumentException("Branch code must contain exactly 3 numeric digits.", nameof(code));
        }
    }

    public static Branch Create(string name, string code)
        => new(Guid.NewGuid(), name, code);

    public void Rename(string name)
    {
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
    }
}
