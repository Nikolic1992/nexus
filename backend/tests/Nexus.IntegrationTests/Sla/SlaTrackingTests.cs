using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Sla;

/// <summary>What people do to tickets and policies, and what that does to deadlines. No background job runs here.</summary>
public sealed class SlaTrackingTests(NexusApiFactory factory)
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(20);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_ticket_is_measured_by_the_policy_of_its_department()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync(firstResponse: null, resolution: 600);
        await admin.AddPolicyAsync(world.It, 60, 240);

        var it = await admin.OpenAsync(world.It);
        var hr = await admin.OpenAsync(world.Hr);

        AssertClose(it.CreatedAt.AddMinutes(60), Target(it, SlaKind.FirstResponse).DueAt);
        AssertClose(it.CreatedAt.AddMinutes(240), Target(it, SlaKind.Resolution).DueAt);
        Assert.Equal(SlaKind.Resolution, Assert.Single(hr.Sla!).Kind);
        AssertClose(hr.CreatedAt.AddMinutes(600), hr.Sla![0].DueAt);
        Assert.Equal(1, it.Version);

        var listed = (await ListAsync(admin, "sort=slaDueAt")).Select(t => (t.Id, t.Sla?.State, t.Sla?.Kind));
        Assert.Equal([(it.Id, SlaState.OnTrack, SlaKind.FirstResponse), (hr.Id, SlaState.OnTrack, SlaKind.Resolution)], listed);
    }

    [Fact]
    public async Task Status_changes_pause_resume_finish_and_reopen()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync(null, 60, 240);
        var ticket = await admin.OpenAsync(world.It);

        ticket = await MoveAsync(admin, await MoveAsync(admin, ticket, "InProgress"), "PendingCustomer");
        var paused = Target(ticket, SlaKind.Resolution);
        Assert.Equal((SlaState.Paused, null, 240), (paused.State, paused.DueAt, paused.RemainingMinutes));
        Assert.Equal(SlaState.OnTrack, Target(ticket, SlaKind.FirstResponse).State);
        Assert.Empty(await ListAsync(admin, "sla=Paused"));

        ticket = await MoveAsync(admin, ticket, "InProgress");
        AssertClose(DateTimeOffset.UtcNow.AddMinutes(240), Target(ticket, SlaKind.Resolution).DueAt);

        ticket = await MoveAsync(admin, ticket, "Resolved");
        Assert.All(ticket.Sla!, t => Assert.Equal((null, false), (t.State, t.IsMissed)));
        Assert.All(ticket.Sla!, t => Assert.NotNull(t.CompletedAt));
        Assert.Null(Assert.Single(await ListAsync(admin, "")).Sla);

        ticket = await MoveAsync(admin, ticket, "Reopened");
        Assert.Equal(SlaState.OnTrack, Target(ticket, SlaKind.Resolution).State);
        Assert.NotNull(Target(ticket, SlaKind.FirstResponse).CompletedAt);
        // One version for each change by a person, and none for the bookkeeping.
        Assert.Equal(6, ticket.Version);
    }

    [Fact]
    public async Task Only_a_public_reply_by_somebody_else_is_the_first_response()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);
        await admin.AddPolicyAsync();
        var ticket = await requester.OpenAsync(world.It);

        await requester.SayAsync(ticket.Id, "Is anybody there?");
        await agent.SayAsync(ticket.Id, "No idea what this is.", isInternal: true);
        Assert.Null(Target(await agent.ReadAsync(ticket.Id), SlaKind.FirstResponse).CompletedAt);

        await agent.SayAsync(ticket.Id, "I am looking into it.");
        var answered = await agent.ReadAsync(ticket.Id);
        Assert.NotNull(Target(answered, SlaKind.FirstResponse).CompletedAt);
        Assert.Null(Target(answered, SlaKind.Resolution).CompletedAt);
        Assert.Equal(1, answered.Version);
    }

    [Fact]
    public async Task Priority_and_department_choose_the_target_in_single_and_bulk_changes()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = (await admin.AddHoursAsync()).Id;
        await admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Post, "/api/v1/sla/policies", new
        {
            name = "IT",
            departmentId = world.It.Id,
            businessHoursId = hours,
            warningPercent = 50,
            targets = new object[]
            {
                new { priority = "Medium", firstResponseMinutes = 60, resolutionMinutes = 600 },
                new { priority = "Critical", firstResponseMinutes = 10, resolutionMinutes = 100 },
            },
        });
        var a = await admin.OpenAsync(world.It);
        var b = await admin.OpenAsync(world.It);

        a = await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{a.Id}", new { version = 1, priority = "Critical" });
        using var bulk = await admin.Browser.SendAsync(
            HttpMethod.Post, "/api/v1/tickets/bulk", new { tickets = new[] { new { b.Id, b.Version } }, priority = "Critical" },
            r => r.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N")));
        b = await admin.ReadAsync(b.Id);

        foreach (var ticket in new[] { a, b })
        {
            Assert.Equal((10, 100), (Target(ticket, SlaKind.FirstResponse).TargetMinutes, Target(ticket, SlaKind.Resolution).TargetMinutes));
            AssertClose(ticket.CreatedAt.AddMinutes(100), Target(ticket, SlaKind.Resolution).DueAt);
        }

        // HR has no policy, and IT none for low priority.
        a = await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{a.Id}/assign", new { version = a.Version, departmentId = world.Hr.Id });
        b = await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{b.Id}", new { version = b.Version, priority = "Low" });
        Assert.Empty(a.Sla!);
        Assert.Empty(b.Sla!);
    }

    [Fact]
    public async Task Finishing_after_the_deadline_records_the_breach_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await admin.AddPolicyAsync();
        var ticket = await agent.OpenAsync(world.It);
        await world.AgeAsync(ticket.Id, TimeSpan.FromHours(5));

        Assert.Equal(SlaState.Breached, Assert.Single(await ListAsync(agent, "sla=Breached")).Sla!.State);
        await admin.SayAsync(ticket.Id, "Sorry for the wait.");
        ticket = await MoveAsync(agent, await agent.ReadAsync(ticket.Id), "Resolved");

        Assert.All(ticket.Sla!, t => Assert.True(t.IsMissed && t.CompletedAt > t.DueAt));
        var breaches = (await agent.HistoryAsync(ticket.Id)).FindAll(h => h.Action == TicketAction.SlaBreached);
        Assert.Equal(["FirstResponse", "Resolution"], breaches.Select(b => b.Changes[0].To).Order());
        Assert.All(breaches, b => Assert.True(b.IsInternal && b.Actor is null));
        Assert.Empty(await ListAsync(agent, "sla=Breached"));
    }

    [Fact]
    public async Task A_first_policy_measures_existing_tickets_from_now_on()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester);
        var tickets = new Dictionary<TicketStatus, Guid>();

        foreach (var status in Enum.GetValues<TicketStatus>())
        {
            tickets[status] = (await requester.OpenAsync(world.It)).Id;
        }

        var answered = (await requester.OpenAsync(world.It)).Id;
        await admin.SayAsync(answered, "On it.");
        await factory.WithDbAsync(async db =>
        {
            foreach (var (status, id) in tickets)
            {
                await db.Tickets.Where(t => t.Id == id).ExecuteUpdateAsync(
                    u => u.SetProperty(t => t.Status, status).SetProperty(t => t.CreatedAt, DateTimeOffset.UtcNow.AddYears(-1)), Cancellation);
            }

            return true;
        });

        await admin.AddPolicyAsync(null, 60, 240);

        foreach (var (status, id) in tickets)
        {
            var ticket = await admin.ReadAsync(id);
            Assert.Equal(1, ticket.Version);

            if (status is TicketStatus.Resolved or TicketStatus.Closed)
            {
                Assert.Empty(ticket.Sla!);
                continue;
            }

            Assert.All(ticket.Sla!, t => Assert.False(t.IsMissed));
            AssertClose(DateTimeOffset.UtcNow.AddMinutes(60), Target(ticket, SlaKind.FirstResponse).DueAt);
            var resolution = Target(ticket, SlaKind.Resolution);
            Assert.Equal(status == TicketStatus.PendingCustomer ? SlaState.Paused : SlaState.OnTrack, resolution.State);
        }

        Assert.Equal(SlaKind.Resolution, Assert.Single((await admin.ReadAsync(answered)).Sla!).Kind);
    }

    [Fact]
    public async Task Changing_policy_hours_or_holidays_moves_open_deadlines_and_keeps_what_was_used()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();
        var policy = await admin.AddPolicyAsync(null, null, 600, hours: hours.Id);
        var ticket = await admin.OpenAsync(world.It);
        await world.AgeAsync(ticket.Id, TimeSpan.FromHours(2));

        policy = await ReplaceAsync(admin, policy, 1_200);
        AssertClose(DateTimeOffset.UtcNow.AddHours(18), (await admin.ReadAsync(ticket.Id)).Sla![0].DueAt);

        // Tomorrow is a holiday: the clock stands still from midnight to midnight.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
        var tomorrow = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime).AddDays(1);
        policy = await ReplaceAsync(admin, policy, 60 * 24 * 5);
        var before = (await admin.ReadAsync(ticket.Id)).Sla![0].DueAt!.Value;
        hours = await admin.Browser.SendAsync<BusinessHoursItem>(
            HttpMethod.Post, $"/api/v1/sla/business-hours/{hours.Id}/holidays",
            new { version = hours.Version, name = "Founders' day", date = tomorrow });
        var after = (await admin.ReadAsync(ticket.Id)).Sla![0].DueAt!.Value;
        // A day can have 23 or 25 hours.
        Assert.InRange(after - before, TimeSpan.FromHours(22.9), TimeSpan.FromHours(25.1));

        hours = await admin.Browser.SendAsync<BusinessHoursItem>(
            HttpMethod.Delete, $"/api/v1/sla/business-hours/{hours.Id}/holidays/{hours.Holidays[0].Id}?version={hours.Version}");
        AssertClose(before, (await admin.ReadAsync(ticket.Id)).Sla![0].DueAt);

        // Without any policy nothing is measured.
        using var gone = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/sla/policies/{policy.Id}?version={policy.Version}");
        Assert.True(gone.IsSuccessStatusCode);
        Assert.Empty((await admin.ReadAsync(ticket.Id)).Sla!);
    }

    /// <summary>A ticket that is created while the policy changes must not end up with the old target.</summary>
    [Fact]
    public async Task No_ticket_slips_through_while_a_policy_changes()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var policy = await admin.AddPolicyAsync(null, 60, 240);

        var changing = Task.Run(async () =>
        {
            for (var minutes = 300; minutes <= 700; minutes += 100)
            {
                policy = await ReplaceAsync(admin, policy, minutes);
            }
        }, Cancellation);
        var opening = Enumerable.Range(0, 40).Select(async i =>
        {
            await Task.Delay(i * 10, Cancellation);
            var ticket = await admin.OpenAsync(world.It);
            return i % 2 == 0 ? await MoveAsync(admin, ticket, "Open") : ticket;
        });
        var tickets = await Task.WhenAll(opening);
        await changing;

        var targets = await factory.WithDbAsync(db => db.SlaTracking
            .Where(s => tickets.Select(t => t.Id).Contains(s.TicketId) && s.Kind == SlaKind.Resolution)
            .Select(s => s.Target)
            .ToListAsync(Cancellation));
        Assert.Equal(40, targets.Count);
        Assert.All(targets, target => Assert.Equal(TimeSpan.FromMinutes(700), target));
    }

    [Fact]
    public async Task The_states_of_the_filter_are_those_of_the_list()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync(null, 60, 240);
        var ids = new List<Guid>();

        // From nothing used to everything missed, with and without an answer, paused and not.
        foreach (var minutes in new[] { 0, 30, 50, 59, 61, 193, 239, 241 })
        {
            foreach (var (isAnswered, isPaused) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                var ticket = await admin.OpenAsync(world.It);
                ids.Add(ticket.Id);
                await world.AgeAsync(ticket.Id, TimeSpan.FromMinutes(minutes));

                if (isAnswered)
                {
                    await factory.WithDbAsync(db => db.SlaTracking
                        .Where(s => s.TicketId == ticket.Id && s.Kind == SlaKind.FirstResponse)
                        .ExecuteUpdateAsync(u => u.SetProperty(s => s.CompletedAt, DateTimeOffset.UtcNow), Cancellation));
                }

                if (isPaused)
                {
                    await MoveAsync(admin, await MoveAsync(admin, ticket, "InProgress"), "PendingCustomer");
                }
            }
        }

        var all = await ListAsync(admin, "");
        Assert.Equal(ids.Count, all.Count);

        foreach (var state in Enum.GetValues<SlaState>())
        {
            var expected = all.FindAll(t => t.Sla?.State == state).Select(t => t.Id).Order().ToList();
            Assert.NotEmpty(expected);
            Assert.Equal(expected, (await ListAsync(admin, $"sla={state}")).Select(t => t.Id).Order());
        }
    }

    [Fact]
    public async Task A_deleted_ticket_has_no_deadline_left()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync();
        var ticket = await admin.OpenAsync(world.It);

        using var deleted = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/tickets/{ticket.Id}?version=1");

        Assert.False(await factory.WithDbAsync(db => db.SlaTracking.AnyAsync(s => s.TicketId == ticket.Id, Cancellation)));
    }

    private static SlaTargetItem Target(TicketDetail ticket, SlaKind kind) => ticket.Sla!.Single(t => t.Kind == kind);

    private static void AssertClose(DateTimeOffset expected, DateTimeOffset? actual)
    {
        Assert.NotNull(actual);
        Assert.InRange(actual.Value, expected - Tolerance, expected + Tolerance);
    }

    private static Task<TicketDetail> MoveAsync(Person person, TicketDetail ticket, string status) =>
        person.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/status", new { version = ticket.Version, status });

    private static async Task<List<TicketListItem>> ListAsync(Person person, string query) =>
        [.. (await person.Browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?pageSize=100&{query}")).Items];

    private static Task<SlaPolicyItem> ReplaceAsync(Person admin, SlaPolicyItem policy, int resolution) =>
        admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Put, $"/api/v1/sla/policies/{policy.Id}", new
        {
            policy.Name,
            departmentId = policy.Department?.Id,
            businessHoursId = policy.BusinessHours.Id,
            policy.WarningPercent,
            targets = policy.Targets.Select(t => t with { ResolutionMinutes = resolution }),
            policy.Version,
        });
}
