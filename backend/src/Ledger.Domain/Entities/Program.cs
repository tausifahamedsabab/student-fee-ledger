using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: programs(id, name, created_at).
/// A program (e.g. a class level / course group) owns courses; students
/// enroll in a program and subscribe to its courses at admission.
/// </summary>
public class Program : Entity
{
    public string Name { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public virtual ICollection<Course> Courses { get; private set; } = new List<Course>();

    public virtual ICollection<Student> Students { get; private set; } = new List<Student>();

    private Program()
    {
    }

    public Program(Guid id, string name, DateTimeOffset createdAtUtc)
        : base(id)
    {
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
        CreatedAtUtc = Guard.RequireUtc(createdAtUtc, nameof(createdAtUtc));
    }

    public static Program Create(string name, DateTimeOffset createdAtUtc)
        => new(Guid.NewGuid(), name, createdAtUtc);

    public void Rename(string name)
    {
        Name = Guard.RequireRequiredString(name, nameof(name), 200);
    }
}
