using System.Net;
using System.Text.Json;
using Nexus.Application.Common;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Sla;

/// <summary>
/// Deadlines, breaches, escalations and rules are for the people who work on a ticket. Everybody else who
/// can see it, above all its requester, learns only what became of the ticket itself.
/// </summary>
public sealed class SlaVisibilityTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private const string RuleName = "Secret escalation rule";

    private static readonly string[] Internal = ["slaApproaching", "slaBreached", "escalated", "ruleApplied", "automationFailed", RuleName];

    private readonly NexusApiFactory factory = database.Host;

    [Fact]
    public async Task Only_people_who_work_on_a_ticket_see_its_targets_and_what_the_rules_did()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester);
        var elsewhere = await world.AddAsync(Roles.Agent, world.People);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await admin.AddPolicyAsync(world.It, 60, 240,
            [new { kind = "FirstResponse", trigger = "Breached", teamId = world.Network.Id }]);
        await admin.AddRuleAsync(RuleName, new { departmentId = world.It.Id, priorities = new[] { "Critical" }, setPriority = "High" });

        // One ticket for each of the two who see it only because it is theirs.
        var tickets = new Dictionary<Person, Guid>
        {
            [requester] = (await requester.OpenCriticalAsync(world.It)).Id,
            [elsewhere] = (await elsewhere.OpenCriticalAsync(world.It)).Id,
        };

        foreach (var id in tickets.Values)
        {
            await world.AgeAsync(id, TimeSpan.FromMinutes(55));
            await factory.RunJobsAsync();
            await world.AgeAsync(id, TimeSpan.FromMinutes(10));
            await factory.RunJobsAsync();
        }

        foreach (var (person, id) in tickets)
        {
            var seen = await person.ReadAsync(id);
            Assert.Null(seen.Sla);
            // What the automation did to the ticket itself is no secret, only why.
            Assert.Equal((world.Network.Id, TicketPriority.High), (seen.Team!.Id, seen.Priority));
            var history = await person.HistoryAsync(id);
            Assert.All(history, h => Assert.False(h.IsInternal));
            Assert.Contains(history, h => h.Actor is null && h.Action == TicketAction.AssignmentChanged);

            Assert.Null(Assert.Single(await ListAsync(person, "")).Sla);
            Assert.Null(Assert.Single(await ListAsync(person, "sort=slaDueAt")).Sla);

            foreach (var state in Enum.GetNames<Nexus.Application.Features.Sla.SlaState>())
            {
                Assert.Empty(await ListAsync(person, $"sla={state}"));
                Assert.Equal(1, await RowsAsync(person, $"sla={state}"));
            }

            await AssertNothingLeaksAsync(person, id);
            var summary = await person.Browser.GetAsync<JsonElement>("/api/v1/dashboard/summary?range=Last7Days");
            var works = person == elsewhere;
            Assert.Equal(works ? JsonValueKind.Number : JsonValueKind.Null, summary.GetProperty("slaBreached").ValueKind);
            Assert.Equal(works ? JsonValueKind.Object : JsonValueKind.Null, summary.GetProperty("slaCompliance").ValueKind);

            if (works)
            {
                Assert.Equal(0, summary.GetProperty("slaBreached").GetInt32());
                Assert.Equal(0, summary.GetProperty("slaCompliance").GetProperty("current").GetProperty("missed").GetInt32());
            }

            // The agent of the department sees all of it.
            Assert.Equal(2, (await agent.ReadAsync(id)).Sla!.Count);
            var told = await agent.HistoryAsync(id);
            Assert.All(
                new[] { TicketAction.SlaApproaching, TicketAction.SlaBreached, TicketAction.Escalated, TicketAction.RuleApplied },
                action => Assert.Contains(told, h => h.Action == action && h.IsInternal && h.Actor is null));
        }

        Assert.Equal(2, (await ListAsync(agent, "sla=Breached")).Count);
        Assert.Equal(2, (await agent.Browser.GetAsync<DashboardSummary>("/api/v1/dashboard/summary?range=Last7Days")).SlaBreached);
    }

    [Fact]
    public async Task The_order_of_a_list_does_not_give_a_deadline_away()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester);
        await admin.AddPolicyAsync(world.It, null, 240);
        var ids = new List<Guid>();

        for (var i = 0; i < 4; i++)
        {
            ids.Add((await requester.OpenAsync(world.It)).Id);
        }

        // The deadlines run against the order in which the tickets were opened.
        await world.AgeAsync(ids[3], TimeSpan.FromMinutes(120));
        await world.AgeAsync(ids[1], TimeSpan.FromMinutes(60));

        Assert.Equal([ids[3], ids[1], ids[0], ids[2]], (await ListAsync(admin, "sort=slaDueAt,number")).Select(t => t.Id));
        Assert.Equal(ids, (await ListAsync(requester, "sort=slaDueAt,number")).Select(t => t.Id));
        Assert.Equal(ids, (await ListAsync(requester, "sort=-slaDueAt,number")).Select(t => t.Id));
    }

    private static async Task AssertNothingLeaksAsync(Person person, Guid id)
    {
        foreach (var path in new[]
        {
            $"/api/v1/tickets/{id}/history?pageSize=100",
            $"/api/v1/tickets/{id}/comments?pageSize=100",
            "/api/v1/dashboard/activity",
            "/api/v1/tickets/export",
        })
        {
            using var response = await person.Browser.SendAsync(HttpMethod.Get, path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.All(Internal, word => Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static async Task<List<TicketListItem>> ListAsync(Person person, string query) =>
        [.. (await person.Browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?{query}")).Items];

    /// <summary>The lines of an export, the headings included.</summary>
    private static async Task<int> RowsAsync(Person person, string query)
    {
        using var response = await person.Browser.SendAsync(HttpMethod.Get, $"/api/v1/tickets/export?{query}");
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
    }
}
