using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class TicketListTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Filters_narrow_the_list_and_values_of_one_filter_widen_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var colleague = await world.AddAsync(Roles.Agent, world.Network);
        var requester = await world.AddAsync(Roles.Requester);
        await CreateAsync(admin, new
        {
            subject = "a",
            description = "x",
            departmentId = world.It.Id,
            priority = "Critical",
            teamId = world.Desk.Id,
            assigneeId = agent.Id,
            categoryId = world.Hardware.Id,
            tags = new[] { "vpn", "urgent" },
            requesterId = requester.Id,
        });
        await CreateAsync(admin, new
        {
            subject = "b",
            description = "x",
            departmentId = world.It.Id,
            priority = "High",
            teamId = world.Network.Id,
            assigneeId = colleague.Id,
            tags = new[] { "vpn" },
        });
        var c = await CreateAsync(admin, new { subject = "c", description = "x", departmentId = world.Hr.Id, priority = "Low" });
        var d = await CreateAsync(admin, new { subject = "d", description = "x", departmentId = world.It.Id });
        await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{d.Id}/status", new { version = 1, status = "InProgress" });
        using var watched = await admin.Browser.SendAsync(HttpMethod.Put, $"/api/v1/tickets/{c.Id}/watch");
        await factory.WithDbAsync(db => db.Tickets.Where(t => t.Id == c.Id || t.Id == d.Id).ExecuteUpdateAsync(
            u => u.SetProperty(t => t.DueAt, DateTimeOffset.UtcNow.AddDays(-1)), Cancellation));
        await factory.WithDbAsync(db => db.Tickets.Where(t => t.Id == c.Id).ExecuteUpdateAsync(
            u => u.SetProperty(t => t.Status, TicketStatus.Resolved), Cancellation));

        foreach (var (filter, expected) in new[]
        {
            ("", "abcd"),
            ("status=New", "ab"),
            ("status=InProgress&status=Resolved", "cd"),
            ("priority=Critical&priority=High", "ab"),
            ($"departmentId={world.It.Id}", "abd"),
            ($"departmentId={world.It.Id}&priority=High", "b"),
            ($"teamId={world.Desk.Id}&teamId={world.Network.Id}", "ab"),
            ("teamId=none", "cd"),
            ($"teamId=none&teamId={world.Desk.Id}", "acd"),
            ($"categoryId={world.Hardware.Id}", "a"),
            ("assignee=none", "cd"),
            ($"assignee={agent.Id}", "a"),
            ($"assignee=none&assignee={agent.Id}", "acd"),
            ("assignee=me", ""),
            ("requester=me", "bcd"),
            ($"requester={requester.Id}", "a"),
            ("tag=VPN", "ab"),
            ("tag=urgent&tag=nothing", "a"),
            ("watching=true", "c"),
            ("overdue=true", "d"),
        })
        {
            Assert.Equal((filter, expected), (filter, await SubjectsAsync(admin, $"{filter}&sort=subject")));
        }

        Assert.Equal("a", await SubjectsAsync(agent, "assignee=me"));
    }

    [Fact]
    public async Task Every_sort_field_works_in_both_directions()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);
        var due = DateTimeOffset.UtcNow.AddDays(3);
        var a = await CreateAsync(admin, new { subject = "a", description = "x", departmentId = world.It.Id, priority = "Low", dueAt = due });
        await CreateAsync(admin, new { subject = "b", description = "x", departmentId = world.Hr.Id, priority = "Critical", requesterId = requester.Id });
        await CreateAsync(admin, new { subject = "c", description = "x", departmentId = world.It.Id, priority = "High", dueAt = due.AddDays(1), assigneeId = agent.Id });
        await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{a.Id}/status", new { version = 1, status = "InProgress" });

        foreach (var (sort, expected) in new[]
        {
            ("", "acb"),
            ("subject", "abc"), ("-subject", "cba"),
            ("number", "abc"), ("-number", "cba"),
            ("createdAt", "abc"), ("-createdAt", "cba"),
            ("updatedAt", "bca"), ("-updatedAt", "acb"),
            ("priority", "acb"), ("-priority", "bca"),
            ("status,subject", "bca"), ("-status,subject", "abc"),
            ("department,-subject", "bca"),
            ("-requester,subject", "bac"),
            // Tickets without a value come last in both directions.
            ("dueAt", "acb"), ("-dueAt", "cab"),
            ("assignee,subject", "cab"), ("-assignee,subject", "cab"),
        })
        {
            Assert.Equal((sort, expected), (sort, await SubjectsAsync(admin, $"sort={sort}")));
        }
    }

    [Theory]
    [InlineData("sort=password")]
    [InlineData("sort=Subject")]
    [InlineData("sort=subject;drop table tickets")]
    [InlineData("sort=subject desc")]
    [InlineData("sort=requester.PasswordHash")]
    [InlineData("sort=subject,subject")]
    [InlineData("sort=subject,number,status,priority")]
    [InlineData("status=Unknown")]
    [InlineData("status=99")]
    [InlineData("priority=1;2")]
    [InlineData("departmentId=abc")]
    [InlineData("teamId=me")]
    [InlineData("assignee=someone")]
    [InlineData("requester=none")]
    [InlineData("watching=maybe")]
    [InlineData("page=0")]
    [InlineData("page=2000000000")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("search=%00")]
    [InlineData("filter=anything")]
    [InlineData("stauts=New")]
    [InlineData("deletedAt=2020-01-01")]
    public async Task Unknown_fields_and_values_are_refused(string query)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"/api/v1/tickets?{query}");
    }

    [Fact]
    public async Task Search_looks_at_the_subject_the_description_and_the_number()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var a = await CreateAsync(admin, new { subject = "VPN disconnects at home", description = "Version 77777.4 on Windows", departmentId = world.It.Id });
        var b = await CreateAsync(admin, new { subject = "Štampač ne radi", description = "Can't print; error C:\\spool\\x", departmentId = world.It.Id });
        await admin.SayAsync(a.Id, "pineapple");

        foreach (var (text, expected) in new[]
        {
            ("vpn", new[] { a.Id }),
            ("VPN disc", [a.Id]),
            ("home vpn", [a.Id]),
            ("77777.4", [a.Id]),
            ("windows version", [a.Id]),
            ("štampač", [b.Id]),
            ("can't", [b.Id]),
            (a.Number, [a.Id]),
            (a.Number.Replace("NEX-0*", "", StringComparison.Ordinal).ToLowerInvariant(), [a.Id]),
            ($"#{long.Parse(b.Number[4..], CultureInfo.InvariantCulture)}", [b.Id]),
            ("vpn štampač", []),
            ("onnect", []),
            // Comments are not searched, because they may be internal.
            ("pineapple", []),
            // Nothing that is typed can act as an operator or break the query.
            ("vpn | štampač", []),
            ("!vpn", [a.Id]),
            ("vpn & !home", [a.Id]),
            ("' OR 1=1 --", []),
            ("(((", []),
            ("vpn:*", [a.Id]),
            ("\\", []),
            ("'\\'", []),
            ("%", []),
        })
        {
            var found = await ListAsync(admin, $"search={Uri.EscapeDataString(text)}");
            Assert.Equal((text, string.Join(' ', expected)), (text, string.Join(' ', found.Items.Select(t => t.Id))));
        }

        Assert.Equal(2, (await ListAsync(admin, "search=%20%20")).TotalCount);
    }

    [Fact]
    public async Task A_ticket_whose_number_is_typed_comes_before_those_that_mention_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It, "The one");
        var mention = await agent.OpenAsync(world.It, $"Same as {ticket.Number}");
        await requester.OpenAsync(world.It, $"Like {ticket.Number}");

        var byDefault = await ListAsync(agent, $"search={ticket.Number}&pageSize=2");
        Assert.Equal((ticket.Id, 3), (byDefault.Items[0].Id, byDefault.TotalCount));
        // Whoever asks for an order gets that order.
        Assert.Equal(mention.Id, (await ListAsync(agent, $"search={ticket.Number}&sort=-subject")).Items[1].Id);
        // The number of a ticket that is out of reach finds nothing but one's own.
        Assert.Equal([$"Like {ticket.Number}"], (await ListAsync(requester, $"search={ticket.Number}")).Items.Select(t => t.Subject));
    }

    [Fact]
    public async Task Pages_follow_each_other_without_gaps_or_repeats()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        foreach (var i in Enumerable.Range(0, 7))
        {
            await admin.OpenAsync(world.It, $"{i}");
        }

        // The same priority everywhere: only the last sort key tells these tickets apart.
        var pages = new List<PagedResult<TicketListItem>>();

        for (var page = 1; page <= 4; page++)
        {
            pages.Add(await ListAsync(admin, $"sort=priority&pageSize=3&page={page}"));
        }

        Assert.Equal([3, 3, 1, 0], pages.Select(p => p.Items.Count));
        Assert.All(pages, p => Assert.Equal((7, 3), (p.TotalCount, p.PageSize)));
        Assert.Equal(7, pages.SelectMany(p => p.Items).Select(t => t.Id).Distinct().Count());
    }

    private static Task<TicketDetail> CreateAsync(Person person, object body) =>
        person.Browser.SendAsync<TicketDetail>(HttpMethod.Post, "/api/v1/tickets", body);

    private static Task<PagedResult<TicketListItem>> ListAsync(Person person, string query) =>
        person.Browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?{query}");

    private static async Task<string> SubjectsAsync(Person person, string query) =>
        string.Concat((await ListAsync(person, query)).Items.Select(t => t.Subject));
}
