using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Nexus.Application.Common;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Dashboard;

/// <summary>Scope, caching, days on which the clocks change, and the less obvious definitions.</summary>
public sealed class DashboardTests(NexusApiFactory factory)
{
    private static readonly string[] Reports = ["summary", "trends", "breakdowns", "performance", "workload", "activity"];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_person_gets_the_numbers_of_their_own_tickets_even_when_others_asked_just_before()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var elsewhere = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var other = await world.AddAsync(Roles.Requester, world.Desk);
        var itAgent = await world.AddAsync(Roles.Agent, world.Desk);
        var itColleague = await world.AddAsync(Roles.Agent, world.Network);
        var hrManager = await world.AddAsync(Roles.Manager, world.People);
        var both = await world.AddAsync(Roles.Manager, world.People, world.Desk);
        var newcomer = await world.AddAsync(Roles.Agent);
        var admin = await world.AddAsync(Roles.Admin);
        var superAdmin = await world.AddAsync(Roles.SuperAdmin);
        var foreignAdmin = await elsewhere.AddAsync(Roles.SuperAdmin);
        await requester.OpenAsync(world.It);
        await requester.OpenAsync(world.Hr);
        await other.OpenAsync(world.It);
        // Seen by its author because they asked for it, but not by their colleague in the same department.
        await itAgent.OpenAsync(world.Hr);

        foreach (var (person, expected, teams) in new[]
        {
            (admin, 4, 3), (requester, 2, 0), (other, 1, 0), (itAgent, 3, 2), (itColleague, 2, 2), (hrManager, 2, 1),
            (both, 4, 3), (newcomer, 0, 0), (superAdmin, 4, 3), (foreignAdmin, 0, 3),
        })
        {
            var summary = await person.Browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary?range=Last7Days");
            var trends = await person.Browser.GetAsync<DashboardTrends>("/api/v1/dashboard/trends?range=Last7Days");
            var breakdowns = await person.Browser.GetAsync<DashboardBreakdowns>("/api/v1/dashboard/breakdowns?range=Last7Days");
            var workload = await person.Browser.GetAsync<DashboardWorkload>("/api/v1/dashboard/workload");
            var activity = await person.Browser.GetAsync<List<DashboardActivityItem>>("/api/v1/dashboard/activity");

            Assert.Equal((person.Name, expected, expected), (person.Name, summary.Created.Current, summary.Open));
            Assert.Equal((person.Name, expected), (person.Name, trends.Points.Sum(p => p.Created)));
            Assert.Equal((person.Name, expected), (person.Name, breakdowns.Total));
            Assert.Equal((person.Name, expected), (person.Name, activity.Count));
            Assert.Equal((person.Name, teams), (person.Name, workload.Teams.Count(t => t.Team is not null)));
        }

        // What an IT agent asked HR for is not part of the workload they answer for.
        var ownWorkload = await itAgent.Browser.GetAsync<DashboardWorkload>("/api/v1/dashboard/workload");
        Assert.All(ownWorkload.Teams, t => Assert.Equal(world.It.Id, t.Department.Id));
        Assert.Equal(2, ownWorkload.Teams.Sum(t => t.Open));
    }

    [Fact]
    public async Task Joining_or_leaving_a_team_changes_the_numbers_at_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await requester.OpenAsync(world.It);
        Assert.Equal(1, await OpenAsync(agent));

        await factory.WithDbAsync(db => db.TeamMembers.Where(m => m.UserId == agent.Id).ExecuteDeleteAsync(Cancellation));
        Assert.Equal(0, await OpenAsync(agent));

        await factory.WithDbAsync(db =>
        {
            db.TeamMembers.Add(TeamMember.Create(world.Network.Id, agent.Id));
            return db.SaveChangesAsync(Cancellation);
        });
        Assert.Equal(1, await OpenAsync(agent));
    }

    [Fact]
    public async Task Reports_are_kept_for_a_minute_and_shared_by_people_who_see_the_same_tickets()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var superAdmin = await world.AddAsync(Roles.SuperAdmin);
        await admin.OpenAsync(world.It);
        var first = await admin.Browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary");
        await admin.OpenAsync(world.It);

        var second = await superAdmin.Browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary");

        Assert.Equal((first.CalculatedAt, 1), (second.CalculatedAt, second.Open));
        // Another period is another report, and the activity is never kept.
        Assert.Equal(2, (await admin.Browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary?range=Today")).Open);
        Assert.Equal(2, (await admin.Browser.GetAsync<List<DashboardActivityItem>>("/api/v1/dashboard/activity")).Count);
    }

    [Theory]
    [InlineData(Roles.Requester, false)]
    [InlineData(Roles.Agent, false)]
    [InlineData(Roles.Manager, true)]
    [InlineData(Roles.Admin, true)]
    [InlineData(Roles.SuperAdmin, true)]
    public async Task Only_people_who_may_read_reports_see_the_performance_of_others(string role, bool allowed)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var person = await world.AddAsync(role, world.Desk);

        foreach (var report in Reports)
        {
            Assert.Equal(
                (report, report == "performance" && !allowed ? HttpStatusCode.Forbidden : HttpStatusCode.OK),
                (report, await person.Browser.StatusOfAsync($"/api/v1/dashboard/{report}")));
        }
    }

    [Theory]
    [InlineData("range=Yesterday")]
    [InlineData("range=17")]
    [InlineData("range=Custom")]
    [InlineData("range=Custom&from=2026-01-01")]
    [InlineData("range=Custom&to=2026-01-01")]
    [InlineData("range=Custom&from=2026-01-02&to=2026-01-01")]
    [InlineData("range=Custom&from=2025-01-01&to=2026-01-02")]
    [InlineData("range=Custom&from=2026-01-01&to=2099-01-01")]
    [InlineData("range=Custom&from=2090-01-01&to=2090-01-01")]
    [InlineData("range=Custom&from=0001-01-01&to=0001-01-02")]
    [InlineData("range=Custom&from=9999-12-31&to=9999-12-31")]
    [InlineData("range=Custom&from=2026-02-30&to=2026-03-01")]
    [InlineData("range=Last7Days&from=2026-01-01")]
    [InlineData("from=2026-01-01&to=2026-01-02")]
    [InlineData("days=7")]
    public async Task Ranges_that_make_no_sense_are_refused(string query)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        foreach (var report in Reports.Take(4))
        {
            var problem = await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"/api/v1/dashboard/{report}?{query}");
            Assert.True(problem.GetProperty("errors").EnumerateObject().Any());
        }
    }

    [Fact]
    public async Task A_day_lasts_from_midnight_to_midnight_in_the_organisation_when_the_clocks_change()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await using var host = At("2027-04-02T10:00Z");
        using var browser = As(admin, host);

        // Summer time begins at 01:00 UTC on 28 March: that day has 23 hours.
        foreach (var created in new[]
        {
            "2027-03-27T22:59:59Z", // The 27th, 23:59:59.
            "2027-03-27T23:00:00Z", // The 28th, 00:00.
            "2027-03-28T00:59:59Z", // 01:59:59, the last second of winter time.
            "2027-03-28T01:00:00Z", // 03:00.
            "2027-03-28T21:59:59Z", // 23:59:59.
            "2027-03-28T22:00:00Z", // The 29th, 00:00.
            // Winter time begins at 01:00 UTC on 25 October 2026: that day has 25 hours.
            "2026-10-24T21:59:59Z", // The 24th, 23:59:59.
            "2026-10-24T22:00:00Z", // The 25th, 00:00.
            "2026-10-25T00:30:00Z", // 02:30, for the first time.
            "2026-10-25T01:30:00Z", // 02:30, for the second time.
            "2026-10-25T22:59:59Z", // 23:59:59.
            "2026-10-25T23:00:00Z", // The 26th, 00:00.
        })
        {
            await AddTicketAsync(world, admin, created);
        }

        var spring = await TrendsAsync("2027-03-28", "2027-03-28");
        Assert.Equal((BucketSize.Hour, 23), (spring.BucketSize, spring.Points.Count));
        Assert.Equal([(0, 1), (1, 1), (2, 1), (22, 1)], Filled(spring));
        Assert.Equal(4, await ListedAsync("2027-03-28", "2027-03-28"));

        var autumn = await TrendsAsync("2026-10-25", "2026-10-25");
        Assert.Equal((BucketSize.Hour, 25), (autumn.BucketSize, autumn.Points.Count));
        Assert.Equal([(0, 1), (2, 1), (3, 1), (24, 1)], Filled(autumn));
        Assert.Equal(4, await ListedAsync("2026-10-25", "2026-10-25"));

        Assert.Equal([(0, 1), (1, 4), (2, 1)], Filled(await TrendsAsync("2027-03-27", "2027-03-29")));
        Assert.Equal([(0, 1), (1, 4), (2, 1)], Filled(await TrendsAsync("2026-10-24", "2026-10-26")));
        Assert.Equal([(0, 6)], Filled(await TrendsAsync("2027-03-01", "2027-03-31")).GroupBy(_ => 0).Select(g => (0, g.Sum(x => x.Item2))));

        // Weeks and months across the change, with the first and the last one cut short.
        var weeks = await TrendsAsync("2027-02-20", "2027-04-02");
        Assert.Equal(BucketSize.Week, weeks.BucketSize);
        Assert.Equal([5, 1], weeks.Points.Where(p => p.Created > 0).Select(p => p.Created));
        var months = await TrendsAsync("2026-09-15", "2027-03-28");
        Assert.Equal(BucketSize.Month, months.BucketSize);
        Assert.Equal([(1, 6), (6, 5)], Filled(months));

        Task<DashboardTrends> TrendsAsync(string from, string to) =>
            browser.GetAsync<DashboardTrends>($"/api/v1/dashboard/trends?range=Custom&from={from}&to={to}");

        async Task<int> ListedAsync(string from, string to) => (await browser.GetAsync<PagedResult<TicketListItem>>(
            $"/api/v1/tickets?createdFrom={from}&createdTo={to}")).TotalCount;

        static IEnumerable<(int, int)> Filled(DashboardTrends trends) =>
            trends.Points.Select((p, i) => (i, p.Created)).Where(p => p.Created > 0);
    }

    [Fact]
    public async Task A_running_day_is_compared_with_yesterday_until_the_same_time()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await using var host = At("2027-03-28T08:00Z");
        using var browser = As(admin, host);
        // It is ten o'clock. Yesterday that was 09:00 UTC, because summer time began during the night.
        await AddTicketAsync(world, admin, "2027-03-27T08:59:00Z");
        await AddTicketAsync(world, admin, "2027-03-27T09:01:00Z");
        await AddTicketAsync(world, admin, "2027-03-26T22:59:00Z");
        await AddTicketAsync(world, admin, "2027-03-28T07:00:00Z");

        var summary = await browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary?range=Today");

        Assert.Equal(new ComparedCount(1, 1), summary.Created);
    }

    [Fact]
    public async Task A_resolution_counts_until_the_ticket_is_reopened_and_belongs_to_whoever_owned_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var manager = await world.AddAsync(Roles.Manager, world.Desk);
        await using var host = At("2027-02-10T10:00Z");
        using var browser = As(manager, host);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var colleague = await world.AddAsync(Roles.Agent, world.Desk);

        // Handed over after it was resolved: the credit stays where the work was done.
        await AddTicketAsync(world, manager, "2027-02-01T10:00:00Z", (ticket, at) =>
        {
            Give(ticket, agent, at);
            ticket.ChangeStatus(TicketStatus.Resolved, agent.Id, at.AddHours(2));
            Give(ticket, colleague, at.AddHours(3));
        });
        // Handed over before: it belongs to the second owner. Closing it changes nothing.
        await AddTicketAsync(world, manager, "2027-02-02T10:00:00Z", (ticket, at) =>
        {
            Give(ticket, agent, at);
            Give(ticket, colleague, at.AddHours(1));
            ticket.ChangeStatus(TicketStatus.Resolved, colleague.Id, at.AddHours(4));
            ticket.ChangeStatus(TicketStatus.Closed, manager.Id, at.AddDays(4));
        });
        // Reopened, and not resolved again.
        await AddTicketAsync(world, manager, "2027-02-03T10:00:00Z", (ticket, at) =>
        {
            Give(ticket, agent, at);
            ticket.ChangeStatus(TicketStatus.Resolved, agent.Id, at.AddHours(1));
            ticket.ChangeStatus(TicketStatus.Reopened, manager.Id, at.AddHours(2));
        });
        // Reopened and resolved again: counts once, on the later day, from the beginning.
        await AddTicketAsync(world, manager, "2027-02-04T10:00:00Z", (ticket, at) =>
        {
            Give(ticket, agent, at);
            ticket.ChangeStatus(TicketStatus.Resolved, agent.Id, at.AddHours(1));
            ticket.ChangeStatus(TicketStatus.Reopened, manager.Id, at.AddHours(2));
            ticket.ChangeStatus(TicketStatus.Resolved, agent.Id, at.AddHours(48));
        });
        // Nobody owned this one.
        await AddTicketAsync(world, manager, "2027-02-05T10:00:00Z", (ticket, at) =>
            ticket.ChangeStatus(TicketStatus.Resolved, manager.Id, at.AddHours(6)));

        var summary = await browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary");
        Assert.Equal((5, 4, 1), (summary.Created.Current, summary.Resolved.Current, summary.Open));
        Assert.Equal((2 + 4 + 48 + 6) * 60 / 4.0, summary.AverageResolutionMinutes.Current!.Value, 0.01);
        Assert.Null(summary.AverageResolutionMinutes.Previous);

        var trends = await browser.GetAsync<DashboardTrends>("/api/v1/dashboard/trends?range=Custom&from=2027-02-01&to=2027-02-07");
        Assert.Equal([1, 1, 0, 0, 1, 1, 0], trends.Points.Select(p => p.Resolved));
        Assert.Equal([120, 240, null, null, 360, 48 * 60, null], trends.Points.Select(p => p.AverageResolutionMinutes));

        var performance = await browser.GetAsync<DashboardPerformance>("/api/v1/dashboard/performance");
        Assert.Equal(
            [(agent.Id, 2, 25 * 60, 1), (colleague.Id, 1, 240, 0)],
            performance.Agents.Select(a => (a.Agent.Id, a.Resolved, (int)Math.Round(a.AverageResolutionMinutes!.Value), a.Open)));
        Assert.Equal([world.It.Id], performance.DepartmentIds);

        void Give(Ticket ticket, Person owner, DateTimeOffset at) => ticket.Place(
            new TicketPlacement(world.It.Id, world.Desk.Id, owner.Id),
            new PlacementNames("IT Support", null, null, null),
            new PlacementNames("IT Support", "Service Desk", owner.Name, null),
            manager.Id,
            at);
    }

    [Fact]
    public async Task Deleted_tickets_and_internal_notes_leave_no_trace()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await requester.OpenAsync(world.It, "Kept");
        var deleted = await requester.OpenAsync(world.It, "Deleted");
        await agent.SayAsync(ticket.Id, "Known fault", isInternal: true);
        await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { version = 1, description = "Shorter", subject = "Kept short" });
        using var gone = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/tickets/{deleted.Id}?version=1");
        Assert.Equal(HttpStatusCode.NoContent, gone.StatusCode);

        foreach (var person in new[] { requester, agent, admin })
        {
            var summary = await person.Browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary");
            var activity = await person.Browser.GetAsync<List<DashboardActivityItem>>("/api/v1/dashboard/activity");

            Assert.Equal((1, 1), (summary.Created.Current, summary.Open));
            Assert.All(activity, a => Assert.Equal("Kept short", a.Ticket.Subject));
            Assert.Equal(
                person == requester
                    ? [TicketAction.Edited, TicketAction.Created]
                    : [TicketAction.Edited, TicketAction.CommentAdded, TicketAction.Created],
                activity.Select(a => a.Action));
            // The text of the old description is not repeated here.
            Assert.Equal(["subject"], activity[0].Changes.Select(c => c.Field));
        }
    }

    [Theory]
    [InlineData("createdFrom=0001-01-01")]
    [InlineData("createdTo=9999-12-31")]
    [InlineData("resolvedFrom=1999-12-31")]
    [InlineData("resolvedTo=2100-01-01")]
    [InlineData("createdFrom=yesterday")]
    [InlineData("dueSoon=perhaps")]
    public async Task The_ticket_list_refuses_dates_it_cannot_work_with(string query)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"/api/v1/tickets?{query}");
    }

    /// <summary>The same API at another time.</summary>
    private WebApplicationFactory<Program> At(string now) => factory.WithClock(new FakeTimeProvider(Instant(now)));

    /// <summary>
    /// Goes on with the session of today. One that began at the other time would be refused, because tokens
    /// are checked against the real clock.
    /// </summary>
    private static BrowserClient As(Person person, WebApplicationFactory<Program> host) =>
        new(host) { AccessToken = person.Browser.AccessToken };

    private static async Task<int> OpenAsync(Person person) =>
        (await person.Browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary")).Open;

    /// <summary>Writes a ticket with a past, which the API does not allow.</summary>
    private static Task<int> AddTicketAsync(
        TicketWorld world,
        Person requester,
        string createdAt,
        Action<Ticket, DateTimeOffset>? work = null) => world.Host.WithDbAsync(async db =>
        {
            var at = Instant(createdAt);
            var ticket = Ticket.Create(
                new NewTicket(
                    world.Organization.Id, requester.Id, world.It.Id, null, null, null, "Old", "Text", TicketPriority.Medium, null, []),
                requester.Id,
                at);
            work?.Invoke(ticket, at);
            db.Tickets.Add(ticket);
            await db.SaveChangesAsync(Cancellation);
            return await db.Tickets
                .Where(t => t.Id == ticket.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.CreatedAt, at), Cancellation);
        });

    private static DateTimeOffset Instant(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
