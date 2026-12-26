namespace Nexus.Application.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

/// <summary>Paging parameters shared by every list. The validators keep them inside sensible limits.</summary>
public interface IPagedQuery
{
    int Page { get; }

    int PageSize { get; }
}

public static class Paging
{
    public const int MaxPageSize = 100;

    /// <summary>Keeps the offset far away from the limits of an integer.</summary>
    public const int MaxPage = 100_000;

    public static IQueryable<T> TakePage<T>(this IQueryable<T> query, IPagedQuery page) =>
        query.Skip((page.Page - 1) * page.PageSize).Take(page.PageSize);
}
