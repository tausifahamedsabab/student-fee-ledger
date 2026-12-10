using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Common;

/// <summary>
/// Shared idempotency-key resolution for payment collection and reversal:
/// the `Idempotency-Key` header wins over the body field; when neither is
/// supplied a fresh server-side GUID is generated for this attempt only
/// (so the request is processed normally but is not replayable).
/// </summary>
internal static class PaymentKeyResolver
{
    public static bool TryResolvePaymentKey(
        HttpRequest request,
        string? bodyKey,
        out string key,
        out ValidationProblemDetails? problem)
    {
        var supplied = SuppliedKey(request, bodyKey);
        if (supplied is { Length: > 100 })
        {
            key = string.Empty;
            problem = Problem("Idempotency-Key must be at most 100 characters.");
            return false;
        }

        key = !string.IsNullOrWhiteSpace(supplied) ? supplied : Guid.NewGuid().ToString();
        problem = null;
        return true;
    }

    public static bool TryResolveReversalKey(
        HttpRequest request,
        string? bodyKey,
        out string key,
        out ValidationProblemDetails? problem)
    {
        var supplied = SuppliedKey(request, bodyKey);
        if (string.IsNullOrWhiteSpace(supplied))
        {
            key = Guid.NewGuid().ToString();
            problem = null;
            return true;
        }

        if (!Guid.TryParse(supplied, out _))
        {
            key = string.Empty;
            problem = Problem("Idempotency-Key header (or idempotencyKey body field) must be a valid UUID.");
            return false;
        }

        key = supplied;
        problem = null;
        return true;
    }

    private static string? SuppliedKey(HttpRequest request, string? bodyKey)
    {
        var headerKey = request.Headers["Idempotency-Key"].FirstOrDefault();
        return !string.IsNullOrWhiteSpace(headerKey) ? headerKey.Trim() : bodyKey?.Trim();
    }

    private static ValidationProblemDetails Problem(string message) => new(
        new Dictionary<string, string[]> { ["idempotencyKey"] = [message] })
    {
        Title = "Validation failed",
        Status = StatusCodes.Status400BadRequest,
    };
}