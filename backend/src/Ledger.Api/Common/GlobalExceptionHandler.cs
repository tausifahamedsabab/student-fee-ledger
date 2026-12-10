using System.Text.Json;
using Ledger.Application.Common.Exceptions;
using Ledger.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Ledger.Api.Common;

/// <summary>
/// Maps application/domain/database failures to RFC 7807 ProblemDetails:
/// 400 validation, 404 not found, 409 duplicate/concurrency conflict,
/// 422 business-rule violations. Anything unrecognised falls through to
/// the default 500 ProblemDetails handling.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            OperationCanceledException => null,
            ValidationException validation => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation failed",
                Detail = validation.Message,
                Extensions = { ["errors"] = validation.Errors },
            },
            // ArgumentException family covers domain argument guards
            // (ArgumentOutOfRangeException, ArgumentNullException included).
            ArgumentException argument => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid request",
                Detail = argument.Message,
            },
            NotFoundException notFound => new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Resource not found",
                Detail = notFound.Message,
            },
            ConflictException conflict => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict",
                Detail = conflict.Message,
            },
            DuplicateKeyException duplicate => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Duplicate or conflicting resource",
                Detail = duplicate.Message,
            },
            BusinessRuleException businessRule => new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Business rule violated",
                Detail = businessRule.Message,
            },
            PaymentAlreadyReversedException alreadyReversed => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict",
                Detail = alreadyReversed.Message,
            },
            DomainException domain => new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Business rule violated",
                Detail = domain.Message,
            },
            DbUpdateConcurrencyException => Conflict(
                "Concurrency conflict",
                "The record was changed by another request. Reload it and try again."),
            DbUpdateException dbUpdate when IsUniqueOrForeignKeyViolation(dbUpdate) => Conflict(
                "Duplicate or conflicting resource",
                "The operation conflicts with existing data (unique or foreign-key constraint)."),
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        problem.Type = $"https://httpstatuses.com/{problem.Status}";
        problem.Instance = httpContext.Request.Path;
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        httpContext.Response.ContentType = "application/problem+json";
        // Write manually: WriteAsJsonAsync would override the content type
        // with application/json, losing the problem+json media type.
        var json = JsonSerializer.Serialize(problem, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await httpContext.Response.WriteAsync(json, cancellationToken);
        return true;
    }

    private static ProblemDetails Conflict(string title, string detail) => new()
    {
        Status = StatusCodes.Status409Conflict,
        Title = title,
        Detail = detail,
    };

    private static bool IsUniqueOrForeignKeyViolation(DbUpdateException exception)
    {
        var postgres = exception.InnerException as PostgresException;
        // 23505 = unique_violation, 23503 = foreign_key_violation.
        return postgres is { SqlState: "23505" or "23503" };
    }
}
