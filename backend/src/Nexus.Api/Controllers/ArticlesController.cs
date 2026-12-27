using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Knowledge;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// The Knowledge Base. Everybody who is signed in reads published articles. A draft answers 404 to people who
/// could not change it, like an article that does not exist.
/// </summary>
[ApiController]
[Route("api/v1/articles")]
public sealed class ArticlesController : ControllerBase
{
    /// <summary>Lists and searches articles.</summary>
    [HttpGet]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<ArticleListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<ArticleListItem>> List(
        [FromQuery] ArticleListQuery query, [FromServices] ArticleHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns one article.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ArticleDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ArticleDetail> Get(Guid id, [FromServices] ArticleHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Finds up to three published articles that may answer a ticket with this subject.</summary>
    [HttpGet("suggestions")]
    [RejectUnknownQuery]
    [ProducesResponseType<IReadOnlyList<ArticleSuggestion>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<ArticleSuggestion>> Suggest(
        [FromQuery] ArticleSuggestionQuery query, [FromServices] ArticleHandler handler, CancellationToken cancellationToken) =>
        handler.SuggestAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Says whether the caller can write articles, and for whom.</summary>
    [HttpGet("abilities")]
    [ProducesResponseType<ArticleAbilities>(StatusCodes.Status200OK)]
    public Task<ArticleAbilities> GetAbilities([FromServices] ArticleHandler handler, CancellationToken cancellationToken) =>
        handler.GetAbilitiesAsync(User.GetUserId(), cancellationToken);

    /// <summary>Creates an article, as a draft or published at once.</summary>
    [HttpPost]
    [HasPermission(Permissions.KnowledgeManage)]
    [ProducesResponseType<ArticleDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ArticleDetail>> Create(
        ArticleRequest request, [FromServices] ArticleHandler handler, CancellationToken cancellationToken)
    {
        var created = await handler.CreateAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Replaces an article. Moving it needs the right to write for both departments.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.KnowledgeManage)]
    [ProducesResponseType<ArticleDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ArticleDetail> Replace(
        Guid id, ArticleRequest request, [FromServices] ArticleHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Deletes an article for good.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.KnowledgeManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id, [FromQuery] int version, [FromServices] ArticleHandler handler, CancellationToken cancellationToken)
    {
        await handler.DeleteAsync(User.GetUserId(), id, version, cancellationToken);
        return NoContent();
    }
}
