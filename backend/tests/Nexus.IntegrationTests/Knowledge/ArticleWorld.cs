using Nexus.Application.Common;
using Nexus.Application.Features.Knowledge;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Knowledge;

/// <summary>Shorthand for writing and finding articles.</summary>
internal static class ArticleWorld
{
    public const string Articles = "/api/v1/articles";

    public static object Content(
        Department? department,
        string title = "Connect to the VPN",
        ArticleState state = ArticleState.Published,
        string body = "Open the client and sign in.",
        Guid? categoryId = null,
        int version = 0) =>
        new { title, body, departmentId = department?.Id, categoryId, state = state.ToString(), version };

    public static Task<ArticleDetail> WriteAsync(
        this Person person,
        Department? department,
        string title = "Connect to the VPN",
        ArticleState state = ArticleState.Published,
        string body = "Open the client and sign in.",
        Guid? categoryId = null) =>
        person.Browser.SendAsync<ArticleDetail>(HttpMethod.Post, Articles, Content(department, title, state, body, categoryId));

    public static Task<PagedResult<ArticleListItem>> ArticlesAsync(this Person person, string query = "") =>
        person.Browser.GetAsync<PagedResult<ArticleListItem>>($"{Articles}{query}");

    public static async Task<string[]> TitlesAsync(this Person person, string query = "") =>
        [.. (await person.ArticlesAsync(query)).Items.Select(a => a.Title)];

    public static async Task<string[]> SuggestedAsync(this Person person, string subject) =>
        [.. (await person.Browser.GetAsync<List<ArticleSuggestion>>($"{Articles}/suggestions?subject={Uri.EscapeDataString(subject)}")).Select(s => s.Title)];
}
