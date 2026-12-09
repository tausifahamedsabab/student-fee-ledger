using System.Globalization;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Common;

/// <summary>
/// Shared `branchId` + `date` parsing for both daily-collection routes
/// (canonical `/api/branches/{branchId}/collections` and the legacy
/// `/api/reports/daily-collection?branchId=…` alias), so both validate
/// identically: branch required, date must be exact `yyyy-MM-dd`
/// (Asia/Dhaka business day).
/// </summary>
public static class DailyCollectionRequest
{
    public static ValidationProblemDetails? Validate(
        Guid? branchId,
        string? date,
        out Guid branchIdValue,
        out DateOnly dateValue)
    {
        branchIdValue = branchId ?? Guid.Empty;
        dateValue = default;

        var errors = new Dictionary<string, string[]>();

        if (!branchId.HasValue || branchId.Value == Guid.Empty)
        {
            errors["branchId"] = ["branchId is required."];
        }

        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dateValue))
        {
            errors["date"] = ["date must be a valid YYYY-MM-DD date (Asia/Dhaka business day)."];
        }

        return errors.Count > 0
            ? new ValidationProblemDetails(errors)
            {
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
            }
            : null;
    }
}
