namespace Ledger.Application.Common;

/// <summary>Normalises paging inputs shared by list use cases.</summary>
public static class Pagination
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public readonly record struct Normalized(int Page, int PageSize, int Skip, int Take);

    public static Normalized Normalize(int? page, int? pageSize)
    {
        var normalizedPage = Math.Max(page ?? DefaultPage, 1);
        var normalizedPageSize = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
        return new Normalized(
            normalizedPage,
            normalizedPageSize,
            Skip: (normalizedPage - 1) * normalizedPageSize,
            Take: normalizedPageSize);
    }
}
