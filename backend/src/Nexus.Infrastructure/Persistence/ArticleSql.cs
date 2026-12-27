using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence.Configurations;
using NpgsqlTypes;

namespace Nexus.Infrastructure.Persistence;

internal sealed class ArticleSql : IArticleSql
{
    /// <summary>A shorter word is compared as a whole. As a beginning, "car" would find "card" and "care".</summary>
    private const int ShortestBeginning = 4;

    public IQueryable<Article> Search(IQueryable<Article> articles, string text) =>
        Matching(articles, TextSearch.ToPrefixQuery(text));

    public IOrderedQueryable<Article> ByRelevance(IQueryable<Article> articles, string text) =>
        InOrder(articles, TextSearch.ToPrefixQuery(text));

    public IOrderedQueryable<Article> About(IQueryable<Article> articles, IReadOnlyCollection<string> words) => InOrder(
        Matching(articles, TextSearch.Join(" | ", words, word => $"{Beginning(word)}A")),
        TextSearch.Join(" | ", words, Beginning));

    private static string Beginning(string word) => word.Length < ShortestBeginning ? "" : "*";

    private static IQueryable<Article> Matching(IQueryable<Article> articles, string query) =>
        articles.Where(a => EF.Property<NpgsqlTsVector>(a, ArticleConfiguration.SearchVector)
            .Matches(EF.Functions.ToTsQuery(TextSearch.Language, query)));

    private static IOrderedQueryable<Article> InOrder(IQueryable<Article> articles, string query) =>
        articles
            .OrderByDescending(a => EF.Property<NpgsqlTsVector>(a, ArticleConfiguration.SearchVector)
                .Rank(EF.Functions.ToTsQuery(TextSearch.Language, query)))
            .ThenByDescending(a => a.UpdatedAt);
}
