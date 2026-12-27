using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.SavedViews;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class SavedViewTests(NexusApiFactory factory)
{
    private const string Path = "/api/v1/saved-views";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_view_can_be_saved_changed_and_deleted()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);

        var b = await SaveAsync(agent, "  Urgent ones ", new { priority = new[] { "Critical" } }, "-priority,dueAt");
        var a = await SaveAsync(agent, "Mine", new { assignee = new[] { "me" } });
        Assert.Equal(("Urgent ones", "-priority,dueAt"), (b.Name, b.Sort));
        Assert.Equal([a.Id, b.Id], (await ListAsync(agent)).Select(v => v.Id));

        var changed = await agent.Browser.SendAsync<SavedViewItem>(
            HttpMethod.Put, $"{Path}/{b.Id}", new { name = "Late ones", filter = new { overdue = true } });
        Assert.Equal((b.Id, "Late ones", null, true, 0), (changed.Id, changed.Name, changed.Sort, changed.Filter!.Overdue, changed.Filter.Priority.Length));
        Assert.Equivalent(changed, (await ListAsync(agent)).Single(v => v.Id == b.Id), strict: true);

        using var deleted = await agent.Browser.SendAsync(HttpMethod.Delete, $"{Path}/{a.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal([b.Id], (await ListAsync(agent)).Select(v => v.Id));
        await agent.Browser.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Delete, $"{Path}/{a.Id}");
    }

    [Fact]
    public async Task Every_filter_comes_back_as_it_was_saved()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var json = $$"""
            {
              "search": "štampač \"x\"", "status": ["New", "PendingCustomer"], "priority": ["High"],
              "departmentId": ["{{world.It.Id}}"], "teamId": ["none", "{{world.Desk.Id}}"], "categoryId": ["{{world.Hardware.Id}}"],
              "assignee": ["me", "none", "{{admin.Id}}"], "requester": "me", "tag": ["vpn"],
              "watching": true, "overdue": true, "dueSoon": true, "sla": ["Breached", "AtRisk"],
              "createdFrom": "2026-01-02", "createdTo": "2026-02-03", "resolvedFrom": "2026-03-04", "resolvedTo": "2026-04-05"
            }
            """;
        var filter = JsonSerializer.Deserialize<JsonElement>(json);

        await SaveAsync(admin, "Everything", filter);

        var stored = (await admin.Browser.GetAsync<JsonElement>(Path))[0].GetProperty("filter");
        Assert.True(JsonElement.DeepEquals(filter, stored), stored.ToString());
    }

    [Fact]
    public async Task Views_of_other_people_do_not_exist()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var owner = await world.AddAsync(Roles.Agent, world.Desk);
        var colleague = await world.AddAsync(Roles.Agent, world.Desk);
        var admin = await world.AddAsync(Roles.SuperAdmin);
        var view = await SaveAsync(owner, "Mine", new { });

        foreach (var other in new[] { colleague, admin })
        {
            Assert.Empty(await ListAsync(other));

            foreach (var id in new[] { view.Id, Guid.NewGuid() })
            {
                await other.Browser.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Delete, $"{Path}/{id}");
                await other.Browser.RefusedAsync(
                    HttpStatusCode.NotFound, HttpMethod.Put, $"{Path}/{id}", new { name = "Taken", filter = new { } });
            }
        }

        Assert.Equal("Mine", Assert.Single(await ListAsync(owner)).Name);
        // The same name is free for everyone else.
        await SaveAsync(colleague, "Mine", new { });
    }

    [Fact]
    public async Task A_name_is_used_once_per_person()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await SaveAsync(agent, "Mine", new { });
        var other = await SaveAsync(agent, "Other", new { });

        var created = await agent.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Path, new { name = "Mine", filter = new { } });
        var renamed = await agent.Browser.RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Put, $"{Path}/{other.Id}", new { name = "Mine", filter = new { } });

        Assert.True(created.GetProperty("errors").TryGetProperty("name", out _));
        Assert.True(renamed.GetProperty("errors").TryGetProperty("name", out _));
        // Its own name is not a clash.
        await agent.Browser.SendAsync<SavedViewItem>(HttpMethod.Put, $"{Path}/{other.Id}", new { name = "Other", filter = new { overdue = true } });

        var statuses = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var response = await agent.Browser.PostAsync(Path, new { name = "At once", filter = new { } });
            return response.StatusCode;
        }));
        Assert.Single(statuses, s => s == HttpStatusCode.Created);
        Assert.Equal(4, statuses.Count(s => s == HttpStatusCode.BadRequest));
    }

    [Theory]
    [InlineData("""{"name":"","filter":{}}""")]
    [InlineData("""{"name":"a\nb","filter":{}}""")]
    [InlineData("""{"name":"a","filter":null}""")]
    [InlineData("""{"name":"a"}""")]
    [InlineData("""{"name":"a","filter":{"assignee":["somebody"]}}""")]
    [InlineData("""{"name":"a","filter":{"stauts":["New"]}}""")]
    [InlineData("""{"name":"a","filter":{"status":["Unknown"]}}""")]
    [InlineData("""{"name":"a","filter":{"status":[99]}}""")]
    [InlineData("""{"name":"a","filter":{"createdFrom":"0001-01-01"}}""")]
    [InlineData("""{"name":"a","filter":{"page":2}}""")]
    [InlineData("""{"name":"a","filter":{},"sort":"password"}""")]
    [InlineData("""{"name":"a","filter":{},"userId":"00000000-0000-0000-0000-000000000001"}""")]
    [InlineData("""{"name":"1234567890123456789012345678901234567890123456789012345678901","filter":{}}""")]
    public async Task What_the_list_would_refuse_cannot_be_saved(string json)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);

        await agent.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Path, JsonSerializer.Deserialize<JsonElement>(json));

        Assert.Empty(await ListAsync(agent));
    }

    /// <summary>What an older version of the program may have left behind.</summary>
    [Theory]
    [InlineData("""{"status":["Escalated"]}""", null)]
    [InlineData("""{"colour":"red"}""", null)]
    [InlineData("""{"assignee":["somebody"]}""", null)]
    [InlineData("""{"status":"New"}""", null)]
    [InlineData("""[]""", null)]
    [InlineData("""null""", null)]
    [InlineData("""{}""", "colour")]
    public async Task A_stored_view_that_is_no_longer_valid_says_so_and_spares_the_others(string filter, string? sort)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var old = await SaveAsync(agent, "Old", new { status = new[] { "New" } });
        await SaveAsync(agent, "Recent", new { status = new[] { "New" } });
        await factory.WithDbAsync(db => db.SavedViews.Where(v => v.Id == old.Id).ExecuteUpdateAsync(
            u => u.SetProperty(v => v.Filter, filter).SetProperty(v => v.Sort, sort), Cancellation));

        var views = await ListAsync(agent);

        Assert.Equal([("Old", true), ("Recent", false)], views.Select(v => (v.Name, v.Filter is null)));
        await agent.Browser.SendAsync<SavedViewItem>(HttpMethod.Put, $"{Path}/{old.Id}", new { name = "Old", filter = new { } });
        Assert.All(await ListAsync(agent), v => Assert.NotNull(v.Filter));
    }

    [Fact]
    public async Task One_person_keeps_fifty_views()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);

        for (var i = 0; i < 50; i++)
        {
            await SaveAsync(agent, $"{i}", new { });
        }

        var problem = await agent.Browser.RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, Path, new { name = "One more", filter = new { } });

        Assert.True(problem.GetProperty("errors").TryGetProperty("name", out _));
    }

    [Fact]
    public async Task Signing_in_is_needed()
    {
        using var browser = new BrowserClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.StatusOfAsync(Path));
    }

    private static Task<List<SavedViewItem>> ListAsync(Person person) => person.Browser.GetAsync<List<SavedViewItem>>(Path);

    private static Task<SavedViewItem> SaveAsync(Person person, string name, object filter, string? sort = null) =>
        person.Browser.SendAsync<SavedViewItem>(HttpMethod.Post, Path, new { name, filter, sort });
}
