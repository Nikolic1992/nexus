using System.Net;
using System.Text.Json;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Knowledge;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Administration;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;
using static Nexus.IntegrationTests.Knowledge.ArticleWorld;

namespace Nexus.IntegrationTests.Knowledge;

/// <summary>Writing, changing and finding articles.</summary>
public sealed class ArticleTests(NexusApiFactory factory)
{
    [Fact]
    public async Task An_article_is_written_published_changed_and_deleted_and_the_log_tells_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        const string Body = "# Title\r\n<script>alert(1)</script> [x](javascript:alert(1))";

        using var response = await agent.Browser.PostAsync(
            Articles, Content(world.It, "  Štampač ne radi ", ArticleState.Draft, Body, world.Hardware.Id));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var draft = (await JsonSerializer.DeserializeAsync<ArticleDetail>(
            await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken), TestJson.Options, TestContext.Current.CancellationToken))!;
        Assert.EndsWith($"{Articles}/{draft.Id}", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(("Štampač ne radi", ArticleState.Draft, 1), (draft.Title, draft.State, draft.Version));
        // Kept as typed: whoever displays it makes it harmless, and an editor has to get back what they wrote.
        Assert.Equal(Body, draft.Body);
        Assert.Null(draft.PublishedAt);
        Assert.Equal((agent.Id, agent.Name), (draft.Author.Id, draft.Author.DisplayName));
        var path = $"{Articles}/{draft.Id}";

        var published = await admin.Browser.SendAsync<ArticleDetail>(
            HttpMethod.Put, path, Content(world.It, "Štampač ne radi", body: Body, categoryId: world.Hardware.Id, version: 1));
        Assert.NotNull(published.PublishedAt);
        Assert.Equal(agent.Id, published.Author.Id);
        var changed = await agent.Browser.SendAsync<ArticleDetail>(HttpMethod.Put, path, Content(world.It, "Printer", version: 2));
        Assert.Equal(published.PublishedAt, changed.PublishedAt);
        Assert.Equal(HttpStatusCode.NoContent, await ArticleAccessTests.StatusAsync(agent, HttpMethod.Delete, $"{path}?version=3"));
        Assert.Equal(HttpStatusCode.NotFound, await agent.Browser.StatusOfAsync(path));

        var log = (await admin.Browser.GetAsync<PagedResult<AuditLogItem>>($"/api/v1/admin/audit-log?entityId={draft.Id}")).Items;
        Assert.Equal(
            [AuditActions.ArticleDeleted, AuditActions.ArticleChanged, AuditActions.ArticleChanged, AuditActions.ArticleCreated],
            log.Select(i => i.Action));
        Assert.Equal(
            [new("title", "Printer", null), new("department", "IT Support", null), new("state", "Published", null)], log[0].Changes);
        Assert.Equal(
            [new("title", "Štampač ne radi", "Printer"), new("category", "Hardware", null), new("body", null, null)], log[1].Changes);
        Assert.Equal([new("state", "Draft", "Published")], log[2].Changes);
        Assert.Equal(
            [
                new("title", null, "Štampač ne radi"), new("department", null, "IT Support"),
                new("category", null, "Hardware"), new("state", null, "Draft"),
            ],
            log[3].Changes);
        Assert.DoesNotContain("script", JsonSerializer.Serialize(log), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_people_do_not_overwrite_each_other()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var one = await world.AddAsync(Roles.Agent, world.Desk);
        var two = await world.AddAsync(Roles.Manager, world.Desk);
        var article = await one.WriteAsync(world.It);
        var path = $"{Articles}/{article.Id}";

        var results = await Task.WhenAll(new[] { one, two }.Select(p => Task.Run(
            () => ArticleAccessTests.StatusAsync(p, HttpMethod.Put, path, Content(world.It, p.Name, version: 1)),
            TestContext.Current.CancellationToken)));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Order());
        await one.Browser.RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Delete, $"{path}?version=1");
        Assert.Equal(2, (await one.Browser.GetAsync<ArticleDetail>(path)).Version);
    }

    [Fact]
    public async Task What_is_no_longer_active_stays_on_its_articles_and_can_be_kept()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var reader = await world.AddAsync(Roles.Requester);
        var article = await agent.WriteAsync(world.It, "Old printer", categoryId: world.Hardware.Id);
        await agent.WriteAsync(world.It, "Draft", ArticleState.Draft);
        await admin.WriteAsync(world.Hr, "Leave", categoryId: world.Leave.Id);
        var path = $"{Articles}/{article.Id}";

        Assert.Equal(1, (await admin.Browser.GetAsync<CategoryImpact>($"/api/v1/categories/{world.Hardware.Id}/impact")).Articles);
        Assert.Equal(2, (await admin.Browser.GetAsync<DepartmentImpact>($"/api/v1/departments/{world.It.Id}/impact")).Articles);

        await admin.Browser.SendAsync<ManagedCategory>(
            HttpMethod.Put, $"/api/v1/categories/{world.Hardware.Id}", new { name = "Hardware", isActive = false, version = 1 });
        var kept = await agent.Browser.SendAsync<ArticleDetail>(
            HttpMethod.Put, path, Content(world.It, "Old printers", categoryId: world.Hardware.Id, version: 1));
        Assert.Equal("Hardware", kept.Category!.Name);
        await RefusedForAsync(agent, "categoryId", Content(world.It, categoryId: world.Hardware.Id));
        await RefusedForAsync(admin, "categoryId", Content(world.It, categoryId: world.Leave.Id));
        await RefusedForAsync(admin, "categoryId", Content(world.It, categoryId: Guid.NewGuid()));

        await admin.Browser.SendAsync<ManagedDepartment>(
            HttpMethod.Put, $"/api/v1/departments/{world.It.Id}", new { name = "IT Support", isActive = false, version = 1 });
        Assert.Equal("Old printers", (await reader.Browser.GetAsync<ArticleDetail>(path)).Title);
        Assert.Equal(["Old printers"], await reader.SuggestedAsync("printers"));
        await RefusedForAsync(admin, "departmentId", Content(world.It));
        kept = await admin.Browser.SendAsync<ArticleDetail>(
            HttpMethod.Put, path, Content(world.It, "Older printers", categoryId: world.Hardware.Id, version: 2));
        Assert.Equal(("Older printers", world.It.Id), (kept.Title, kept.Department!.Id));

        // Moved away, it can't come back.
        await admin.Browser.SendAsync<ArticleDetail>(HttpMethod.Put, path, Content(world.Hr, version: 3));
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Put, path, Content(world.It, version: 4));
    }

    [Fact]
    public async Task Incomplete_and_odd_articles_are_refused()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        await RefusedForAsync(admin, "title", Content(world.It, " "));
        await RefusedForAsync(admin, "title", Content(world.It, new string('x', Article.TitleMaxLength + 1)));
        await RefusedForAsync(admin, "title", Content(world.It, "two\nlines"));
        await RefusedForAsync(admin, "body", Content(world.It, body: " \n "));
        await RefusedForAsync(admin, "body", Content(world.It, body: new string('x', Article.BodyMaxLength + 1)));
        await RefusedForAsync(admin, "categoryId", Content(null, categoryId: world.Hardware.Id));
        await RefusedForAsync(admin, "departmentId", new { title = "x", body = "x", departmentId = Guid.NewGuid(), state = "Draft" });
        await RefusedForAsync(admin, "state", new { title = "x", body = "x" });
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Articles, new { title = "x", body = "x", state = "Archived" });
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Articles, new { title = "x", body = "x", state = "Draft", authorId = admin.Id });

        // The longest one fits, also into the search column.
        var longest = string.Concat(Enumerable.Range(0, 4000).Select(i => $"{i:0000} "))[..^1];
        Assert.Equal(longest, (await admin.WriteAsync(world.It, new string('ž', Article.TitleMaxLength), body: longest)).Body);
        Assert.Single(await admin.TitlesAsync("?search=3999"));
    }

    [Fact]
    public async Task The_list_is_searched_filtered_and_sorted_by_the_server()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.WriteAsync(world.It, "Štampač u hodniku", body: "Papir i toner.", categoryId: world.Hardware.Id);
        await admin.WriteAsync(world.It, "Laptop", body: "Priključi štampač na laptop.");
        await admin.WriteAsync(null, "House rules");
        await admin.WriteAsync(world.Hr, "Holidays", ArticleState.Draft);

        // A match in the title counts more than one in the text, whichever is newer.
        Assert.Equal(["Štampač u hodniku", "Laptop"], await admin.TitlesAsync("?search=ŠTAMP"));
        Assert.Equal(["Laptop", "Štampač u hodniku"], await admin.TitlesAsync("?search=ŠTAMP&sort=title"));
        Assert.Equal(["Štampač u hodniku"], await admin.TitlesAsync("?search=toner%20štampač"));
        Assert.Empty(await admin.TitlesAsync("?search=nothing%20like%20it"));
        Assert.Empty(await admin.TitlesAsync("?search=%26%20%7C%20!%20%27%20%5C%20%3A*"));
        Assert.Equal(["Holidays", "House rules", "Laptop", "Štampač u hodniku"], await admin.TitlesAsync());
        Assert.Equal(["House rules"], await admin.TitlesAsync("?departmentId=none"));
        Assert.Equal(["Holidays", "House rules"], await admin.TitlesAsync($"?departmentId=none&departmentId={world.Hr.Id}&sort=title"));
        Assert.Equal(["Štampač u hodniku"], await admin.TitlesAsync($"?categoryId={world.Hardware.Id}"));
        Assert.Equal(["Holidays"], await admin.TitlesAsync("?state=Draft"));
        var second = await admin.ArticlesAsync("?sort=-title&page=2&pageSize=3");
        Assert.Equal((4, "Holidays"), (second.TotalCount, second.Items.Single().Title));

        foreach (var query in new[] { "sort=body", "sort=authorId", "departmentId=x", "state=x", "pageSize=0", "status=Draft", $"search={new string('x', 101)}" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, await admin.Browser.StatusOfAsync($"{Articles}?{query}"));
        }
    }

    [Fact]
    public async Task A_subject_suggests_the_articles_whose_titles_are_about_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester);
        await admin.WriteAsync(world.It, "Connect to the VPN from home", body: "Hotel networks block it.");
        await admin.WriteAsync(world.It, "The printer does not print", body: "Look at the display. No VPN needed.");
        await admin.WriteAsync(world.Hr, "Get a new access card");
        await admin.WriteAsync(null, "House rules", body: "The printer is not a toy.");

        Assert.Equal(["Connect to the VPN from home"], await requester.SuggestedAsync("My VPN isn't working at home"));
        Assert.Equal(["The printer does not print"], await requester.SuggestedAsync("Printer on fire!!"));
        // The word being typed counts from its fourth letter. A short one is compared as a whole.
        Assert.Equal(["The printer does not print"], await requester.SuggestedAsync("prin"));
        Assert.Empty(await requester.SuggestedAsync("car"));
        Assert.Equal(["Get a new access card"], await requester.SuggestedAsync("lost my card"));

        foreach (var nothing in new[] { "", "a", "it does not work, please help", "' | ! & :* \\", "display", "🖨️🖨️🖨️" })
        {
            Assert.Empty(await requester.SuggestedAsync(nothing));
        }

        for (var i = 0; i < 4; i++)
        {
            await admin.WriteAsync(world.It, $"Printer guide {i}");
        }

        Assert.Equal(3, (await requester.SuggestedAsync("printer")).Length);
        Assert.Equal("Connect to the VPN from home", (await requester.SuggestedAsync("vpn from home without printer"))[0]);
        Assert.Equal(HttpStatusCode.BadRequest, await requester.Browser.StatusOfAsync($"{Articles}/suggestions?subject={new string('x', 201)}"));
        Assert.Equal(HttpStatusCode.OK, await requester.Browser.StatusOfAsync($"{Articles}/suggestions"));
    }

    private static async Task RefusedForAsync(Person person, string field, object body)
    {
        var problem = await person.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Articles, body);
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"{field}: {problem}");
    }
}
