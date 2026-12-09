namespace Ledger.Domain.Common;

/// <summary>
/// A business-rule violation detected by a domain/application rule
/// (HTTP 422 via the API exception handler). Derives from
/// <see cref="DomainException"/> so existing handling continues to apply
/// consistently to both types.
/// </summary>
public sealed class BusinessRuleException(string message) : DomainException(message)
{
}
