namespace Ledger.Application.Common.Exceptions;

/// <summary>
/// Translation of a PostgreSQL unique-violation (SQLSTATE 23505) raised
/// inside a unit-of-work transaction, thrown after rollback. Lets the
/// Application layer react (e.g. idempotency replay lookup) without
/// depending on EF Core/Npgsql types. The API layer maps it to 409.
/// </summary>
public sealed class DuplicateKeyException(string message, Exception? innerException = null)
    : Exception(message, innerException)
{
}
