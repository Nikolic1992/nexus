using Nexus.Domain.Entities;

namespace Nexus.Application.Interfaces;

/// <summary>The searches in articles, which need PostgreSQL features LINQ cannot express.</summary>
public interface IArticleSql
{
    /// <summary>Keeps articles whose title or text contains every word, or a word starting with it.</summary>
    IQueryable<Article> Search(IQueryable<Article> articles, string text);

    /// <summary>The best answers to a search first. A word in the title counts for more than one in the text.</summary>
    IOrderedQueryable<Article> ByRelevance(IQueryable<Article> articles, string text);

    /// <summary>
    /// Keeps articles whose title has at least one of the words, those that have most to do with all of them
    /// first.
    /// </summary>
    /// <param name="articles">The articles to choose from.</param>
    /// <param name="words">In lower case, at least one.</param>
    IOrderedQueryable<Article> About(IQueryable<Article> articles, IReadOnlyCollection<string> words);
}
