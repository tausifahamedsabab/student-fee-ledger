namespace Ledger.Domain.Common;

/// <summary>
/// Raised when a payment that already has a reversal is reversed again.
/// Mapped to HTTP 409 by the API exception handler.
/// </summary>
public sealed class PaymentAlreadyReversedException(string message) : DomainException(message);