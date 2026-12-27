using System.Linq.Expressions;

namespace Nexus.Application.Common;

/// <summary>
/// The sort fields a list offers. Names from the client select an expression written here; they never
/// become part of a query themselves.
/// </summary>
public sealed class SortMap<TRow>
{
    private const int MaxTerms = 3;

    private readonly Dictionary<string, Func<IQueryable<TRow>, bool, bool, IOrderedQueryable<TRow>>> fields =
        new(StringComparer.Ordinal);

    public IEnumerable<string> Names => fields.Keys;

    /// <summary>Rows where <paramref name="isMissing"/> holds come last in both directions.</summary>
    public SortMap<TRow> Add<TKey>(
        string name, Expression<Func<TRow, TKey>> key, Expression<Func<TRow, bool>>? isMissing = null)
    {
        fields.Add(name, (query, descending, isFirst) =>
        {
            if (isMissing is not null)
            {
                query = Order(query, isMissing, descending: false, isFirst);
                isFirst = false;
            }

            return Order(query, key, descending, isFirst);
        });
        return this;
    }

    /// <summary>Accepts terms such as "-updatedAt,number". A minus sign means descending.</summary>
    public bool IsValid(string? sort) => Parse(sort) is not null;

    /// <summary>The caller adds a unique last key, so that rows cannot repeat or go missing between pages.</summary>
    /// <param name="query">The rows.</param>
    /// <param name="sort">A validated expression, or nothing.</param>
    /// <param name="fallback">The order when none was asked for.</param>
    /// <param name="first">Rows that come before all others, whatever the order.</param>
    public IOrderedQueryable<TRow> Apply(
        IQueryable<TRow> query, string? sort, string fallback, Expression<Func<TRow, bool>>? first = null)
    {
        var terms = Parse(string.IsNullOrWhiteSpace(sort) ? fallback : sort)
            ?? throw new ArgumentException("The sort expression was not validated.", nameof(sort));

        if (first is not null)
        {
            query = query.OrderByDescending(first);
        }

        for (var i = 0; i < terms.Count; i++)
        {
            query = fields[terms[i].Name](query, terms[i].Descending, i == 0 && first is null);
        }

        return (IOrderedQueryable<TRow>)query;
    }

    private List<(string Name, bool Descending)>? Parse(string? sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
        {
            return [];
        }

        var terms = sort.Split(',').Select(t => (Name: t.TrimStart('-'), Descending: t.StartsWith('-'))).ToList();

        return terms.Count <= MaxTerms
            && terms.TrueForAll(t => fields.ContainsKey(t.Name))
            && terms.DistinctBy(t => t.Name).Count() == terms.Count
            ? terms
            : null;
    }

    private static IOrderedQueryable<TRow> Order<TKey>(
        IQueryable<TRow> query, Expression<Func<TRow, TKey>> key, bool descending, bool isFirst) =>
        (isFirst, descending) switch
        {
            (true, false) => query.OrderBy(key),
            (true, true) => query.OrderByDescending(key),
            (false, false) => ((IOrderedQueryable<TRow>)query).ThenBy(key),
            (false, true) => ((IOrderedQueryable<TRow>)query).ThenByDescending(key),
        };
}
