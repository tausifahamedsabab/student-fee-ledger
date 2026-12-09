namespace Ledger.Application.Common.Interfaces;

/// <summary>Abstraction over the current UTC time for testability.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
