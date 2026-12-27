using System.Net;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Knowledge;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Administration;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;
using static Nexus.IntegrationTests.Knowledge.ArticleWorld;

namespace Nexus.IntegrationTests.Knowledge;

/// <summary>Who reads, writes and even knows of an article.</summary>
public sealed class ArticleAccessTests(NexusApiFactory factory)
{
    private const HttpStatusCode Ok = HttpStatusCode.OK;
    private const HttpStatusCode Created = HttpStatusCode.Created;
    private const HttpStatusCode Gone = HttpStatusCode.NoContent;
    private const HttpStatusCode No = HttpStatusCode.Forbidden;
    private const HttpStatusCode Missing = HttpStatusCode.NotFound;

    /// <summary>
    /// The table of the product requirements. Staff here work in IT only. "Both" is an article of the whole
    /// organisation.
    /// </summary>
    [Theory]
    [InlineData(Roles.Requester, No, No, No, Missing, Missing, Missing, No, No)]
    [InlineData(Roles.Agent, Created, No, No, Ok, Missing, Missing, Ok, Gone)]
    [InlineData(Roles.Manager, Created, No, No, Ok, Missing, Missing, Ok, Gone)]
    [InlineData(Roles.Admin, Created, Created, Created, Ok, Ok, Ok, Ok, Gone)]
    [InlineData(Roles.SuperAdmin, Created, Created, Created, Ok, Ok, Ok, Ok, Gone)]
    public async Task Each_role_does_what_the_table_says(
        string role,
        HttpStatusCode writeOwn,
        HttpStatusCode writeOther,
        HttpStatusCode writeForAll,
        HttpStatusCode readOwnDraft,
        HttpStatusCode readOtherDraft,
        HttpStatusCode readDraftForAll,
        HttpStatusCode changeOwn,
        HttpStatusCode deleteOwn)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var person = role is Roles.Agent or Roles.Manager ? await world.AddAsync(role, world.Desk) : await world.AddAsync(role);
        var wide = role is Roles.Admin or Roles.SuperAdmin;

        Assert.Equal(writeOwn, await StatusAsync(person, HttpMethod.Post, Articles, Content(world.It)));
        Assert.Equal(writeOther, await StatusAsync(person, HttpMethod.Post, Articles, Content(world.Hr)));
        Assert.Equal(writeForAll, await StatusAsync(person, HttpMethod.Post, Articles, Content(null)));

        foreach (var (department, read, change, delete) in new[]
        {
            (world.It, readOwnDraft, changeOwn, deleteOwn),
            (world.Hr, readOtherDraft, wide ? Ok : No, wide ? Gone : No),
            (null, readDraftForAll, wide ? Ok : No, wide ? Gone : No),
        })
        {
            var published = await admin.WriteAsync(department, "Published");
            var draft = await admin.WriteAsync(department, "Draft", ArticleState.Draft);
            var mayChange = change == Ok;

            Assert.Equal(mayChange, (await person.Browser.GetAsync<ArticleDetail>($"{Articles}/{published.Id}")).MayChange);
            Assert.Equal(mayChange, (await person.ArticlesAsync("?search=published&pageSize=100")).Items.Single(a => a.Id == published.Id).MayChange);
            Assert.Equal(change, await StatusAsync(person, HttpMethod.Put, $"{Articles}/{published.Id}", Content(department, "Changed", version: 1)));
            Assert.Equal(delete, await StatusAsync(person, HttpMethod.Delete, $"{Articles}/{published.Id}?version={(mayChange ? 2 : 1)}"));

            // Whoever cannot change a draft does not learn that it exists. Without the permission at all, the
            // answer is the same for every identifier.
            Assert.Equal(read, await person.Browser.StatusOfAsync($"{Articles}/{draft.Id}"));
            var refusal = role == Roles.Requester ? No : Missing;
            var isMine = read == Ok;
            Assert.Equal(isMine ? Ok : refusal, await StatusAsync(person, HttpMethod.Put, $"{Articles}/{draft.Id}", Content(department, "x", version: 1)));
            Assert.Equal(isMine ? Gone : refusal, await StatusAsync(person, HttpMethod.Delete, $"{Articles}/{draft.Id}?version={(isMine ? 2 : 1)}"));
            Assert.Equal(refusal, await StatusAsync(person, HttpMethod.Put, $"{Articles}/{Guid.NewGuid()}", Content(world.It, version: 1)));
        }

        var abilities = await person.Browser.GetAsync<ArticleAbilities>($"{Articles}/abilities");
        Assert.Equal(new ArticleAbilities(writeOwn == Created, wide), abilities);
    }

    [Fact]
    public async Task A_draft_is_found_only_by_those_who_can_change_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var writer = await world.AddAsync(Roles.Agent, world.Desk);
        var published = await writer.WriteAsync(world.It, "Zeppelin basics", categoryId: world.Hardware.Id);
        await writer.WriteAsync(world.It, "Zeppelin secrets", ArticleState.Draft, categoryId: world.Hardware.Id);
        string[] both = ["Zeppelin basics", "Zeppelin secrets"];
        Person[] readers =
        [
            await world.AddAsync(Roles.Requester), await world.AddAsync(Roles.Agent, world.People),
            await world.AddAsync(Roles.Manager, world.People), await world.AddAsync(Roles.Agent),
        ];
        string[] ways =
        [
            "", "?search=zeppelin", "?search=secrets", "?state=Draft", "?state=Draft&state=Published", "?sort=state", "?sort=-state",
            "?sort=title", $"?departmentId={world.It.Id}", $"?categoryId={world.Hardware.Id}", "?pageSize=1&page=2", "?search=zeppelin&sort=-updatedAt",
        ];

        foreach (var reader in readers)
        {
            foreach (var way in ways)
            {
                var found = await reader.ArticlesAsync(way);
                Assert.True(found.TotalCount <= 1, way);
                Assert.All(found.Items, a => Assert.Equal(published.Id, a.Id));
            }

            Assert.Equal(1, (await reader.ArticlesAsync()).TotalCount);
            Assert.Equal(0, (await reader.ArticlesAsync("?search=secrets")).TotalCount);
            Assert.Equal(0, (await reader.ArticlesAsync("?state=Draft")).TotalCount);
            Assert.Equal(["Zeppelin basics"], await reader.SuggestedAsync("Zeppelin secrets"));
            Assert.Empty(await reader.SuggestedAsync("secrets"));
        }

        foreach (var owner in new[] { admin, writer })
        {
            Assert.Equal(both, await owner.TitlesAsync("?sort=title"));
            Assert.Equal(["Zeppelin secrets"], await owner.TitlesAsync("?state=Draft"));
            // Somebody who opens a ticket needs an answer, and a draft is not one yet.
            Assert.Equal(["Zeppelin basics"], await owner.SuggestedAsync("Zeppelin secrets"));
        }

        // Taken offline again, it disappears for readers at once.
        await writer.Browser.SendAsync<ArticleDetail>(
            HttpMethod.Put, $"{Articles}/{published.Id}", Content(world.It, "Zeppelin basics", ArticleState.Draft, version: 1));
        Assert.Equal(HttpStatusCode.NotFound, await readers[0].Browser.StatusOfAsync($"{Articles}/{published.Id}"));
        Assert.Empty(await readers[0].TitlesAsync());
        Assert.Empty(await readers[0].SuggestedAsync("Zeppelin"));
    }

    /// <summary>Otherwise an agent could publish in the name of a department they have nothing to do with.</summary>
    [Fact]
    public async Task Moving_an_article_needs_both_departments()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var it = await world.AddAsync(Roles.Agent, world.Desk);
        var both = await world.AddAsync(Roles.Manager, world.Desk, world.People);
        var article = await it.WriteAsync(world.It, categoryId: world.Hardware.Id);
        var path = $"{Articles}/{article.Id}";

        await it.Browser.RefusedAsync(No, HttpMethod.Put, path, Content(world.Hr, version: 1));
        await it.Browser.RefusedAsync(No, HttpMethod.Put, path, Content(null, version: 1));
        await both.Browser.RefusedAsync(No, HttpMethod.Put, path, Content(null, version: 1));

        var moved = await both.Browser.SendAsync<ArticleDetail>(HttpMethod.Put, path, Content(world.Hr, version: 1));
        Assert.Equal((world.Hr.Id, null, 2), (moved.Department!.Id, moved.Category?.Id, moved.Version));

        // Published, the old owner still reads it, and can no longer take it back.
        Assert.False((await it.Browser.GetAsync<ArticleDetail>(path)).MayChange);
        await it.Browser.RefusedAsync(No, HttpMethod.Put, path, Content(world.It, version: 2));

        var wide = await admin.Browser.SendAsync<ArticleDetail>(HttpMethod.Put, path, Content(null, version: 2));
        Assert.Null(wide.Department);
        await both.Browser.RefusedAsync(No, HttpMethod.Put, path, Content(world.It, version: 3));
        await both.Browser.RefusedAsync(No, HttpMethod.Delete, $"{path}?version=3");
    }

    [Fact]
    public async Task Leaving_the_last_team_of_a_department_ends_writing_for_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var draft = await agent.WriteAsync(world.It, state: ArticleState.Draft);

        await admin.LeaveAsync(world.Desk, agent);

        // Also for the author.
        Assert.Equal(Missing, await agent.Browser.StatusOfAsync($"{Articles}/{draft.Id}"));
        Assert.Equal(new ArticleAbilities(false, false), await agent.Browser.GetAsync<ArticleAbilities>($"{Articles}/abilities"));
        await agent.Browser.RefusedAsync(No, HttpMethod.Post, Articles, Content(world.It));
    }

    [Fact]
    public async Task Another_organisation_does_not_exist()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var other = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.SuperAdmin);
        var stranger = await other.AddAsync(Roles.SuperAdmin);
        var article = await admin.WriteAsync(world.It, "Quokka care");

        Assert.Equal(Missing, await stranger.Browser.StatusOfAsync($"{Articles}/{article.Id}"));
        await stranger.Browser.RefusedAsync(Missing, HttpMethod.Put, $"{Articles}/{article.Id}", Content(other.It, version: 1));
        await stranger.Browser.RefusedAsync(Missing, HttpMethod.Delete, $"{Articles}/{article.Id}?version=1");
        Assert.Empty(await stranger.TitlesAsync());
        Assert.Empty(await stranger.TitlesAsync($"?departmentId={world.It.Id}"));
        Assert.Empty(await stranger.SuggestedAsync("Quokka"));
        var problem = await stranger.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Articles, Content(world.It));
        Assert.True(problem.GetProperty("errors").TryGetProperty("departmentId", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/suggestions?subject=printer")]
    [InlineData("/abilities")]
    [InlineData("/0197a1b2-0000-7000-8000-000000000000")]
    public async Task Nobody_reads_without_signing_in(string path)
    {
        using var browser = new BrowserClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.StatusOfAsync(Articles + path));
    }

    internal static async Task<HttpStatusCode> StatusAsync(Person person, HttpMethod method, string path, object? body = null)
    {
        using var response = await person.Browser.SendAsync(method, path, body);
        return response.StatusCode;
    }
}

/// <summary>What a role may do is shared by everybody in the database, so this has one of its own.</summary>
public sealed class ArticleRoleTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_edited_role_applies_at_once_and_a_permission_without_a_department_opens_nothing()
    {
        using var world = await TicketWorld.CreateAsync(database.Host);
        var super = await world.AddAsync(Roles.SuperAdmin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var draft = await agent.WriteAsync(world.It, state: ArticleState.Draft);

        await super.ChangeRoleAsync(Roles.Agent, [.. Roles.DefaultPermissions[Roles.Agent].Except([Permissions.KnowledgeManage])]);

        Assert.Equal(HttpStatusCode.NotFound, await agent.Browser.StatusOfAsync($"{Articles}/{draft.Id}"));
        Assert.Empty(await agent.TitlesAsync("?state=Draft"));
        await agent.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Articles, Content(world.It));
        Assert.Equal(new ArticleAbilities(false, false), await agent.Browser.GetAsync<ArticleAbilities>($"{Articles}/abilities"));

        // An administrator without it still sees every ticket, but no draft, and is not told how many there are.
        var admin = await world.AddAsync(Roles.Admin);
        var impact = $"/api/v1/departments/{world.It.Id}/impact";
        Assert.Equal(1, (await admin.Browser.GetAsync<DepartmentImpact>(impact)).Articles);
        await super.ChangeRoleAsync(Roles.Admin, [.. Roles.DefaultPermissions[Roles.Admin].Except([Permissions.KnowledgeManage])]);
        Assert.Equal(0, (await admin.Browser.GetAsync<DepartmentImpact>(impact)).Articles);
        Assert.Equal(HttpStatusCode.NotFound, await admin.Browser.StatusOfAsync($"{Articles}/{draft.Id}"));

        // Put into the table past the API, it gives a requester nothing.
        await database.Host.WithDbAsync(async db =>
        {
            var role = await db.Roles.SingleAsync(r => r.Name == Roles.Requester, Cancellation);
            db.RolePermissions.Add(RolePermission.Create(role.Id, Permissions.KnowledgeManage));
            return await db.SaveChangesAsync(Cancellation);
        });
        var requester = await world.AddAsync(Roles.Requester, world.Desk);
        Assert.Equal(HttpStatusCode.NotFound, await requester.Browser.StatusOfAsync($"{Articles}/{draft.Id}"));
        Assert.Empty(await requester.TitlesAsync());
        await requester.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Articles, Content(world.It));
        await requester.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Articles, Content(null));
    }
}
