using Ledger.Application.Common.Models;

namespace Ledger.Api.Contracts;

/// <summary>API paging envelope for list endpoints.</summary>
public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages)
{
    public static PagedResponse<TResponse> From<TItem, TResponse>(
        PagedResult<TItem> source,
        Func<TItem, TResponse> selector)
        => new(
            source.Items.Select(selector).ToList(),
            source.TotalCount,
            source.Page,
            source.PageSize,
            source.TotalPages);
}
