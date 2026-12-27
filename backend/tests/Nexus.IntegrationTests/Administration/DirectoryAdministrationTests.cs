using System.Net;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Administration;

public sealed class DirectoryAdministrationTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_department_can_be_chosen_at_once_and_leaves_a_trace()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        // Fills the cache.
        Assert.Equal(2, (await admin.Browser.GetAsync<List<DepartmentChoice>>("/api/v1/departments")).Count);

        var legal = await admin.Browser.SendAsync<ManagedDepartment>(
            HttpMethod.Post, "/api/v1/departments", new { key = " legal ", name = "Legal", description = "Contracts." });
        var team = await admin.Browser.SendAsync<ManagedTeam>(
            HttpMethod.Post, "/api/v1/teams", new { departmentId = legal.Id, name = "Counsel" });
        var category = await admin.Browser.SendAsync<ManagedCategory>(
            HttpMethod.Post, "/api/v1/categories", new { departmentId = legal.Id, name = "Contract" });

        Assert.Equal(("LEGAL", 1, true), (legal.Key, legal.Version, legal.IsActive));
        Assert.Contains(await admin.Browser.GetAsync<List<DepartmentChoice>>("/api/v1/departments"), d => d.Id == legal.Id);
        Assert.Equal([team.Id], (await admin.Browser.GetAsync<List<TeamItem>>($"/api/v1/teams?departmentId={legal.Id}")).Select(t => t.Id));
        Assert.Equal([category.Id], (await admin.Browser.GetAsync<List<CategoryItem>>($"/api/v1/categories?departmentId={legal.Id}")).Select(t => t.Id));
        var entry = await admin.LastAuditAsync(legal.Id);
        Assert.Equal((AuditActions.DepartmentCreated, "Legal", admin.Id), (entry.Action, entry.EntityName, entry.Actor!.Id));
        Assert.Contains(new AuditChange("key", null, "LEGAL"), entry.Changes);
        Assert.Equal(AuditActions.TeamCreated, (await admin.LastAuditAsync(team.Id)).Action);
        Assert.Equal(AuditActions.CategoryCreated, (await admin.LastAuditAsync(category.Id)).Action);

        foreach (var (path, body, field) in new (string, object, string)[]
        {
            ("/api/v1/departments", new { key = "legal", name = "Law" }, "key"),
            ("/api/v1/departments", new { key = "LAW", name = "Legal " }, "name"),
            ("/api/v1/departments", new { key = "L W", name = "Law" }, "key"),
            ("/api/v1/teams", new { departmentId = legal.Id, name = "Counsel" }, "name"),
            ("/api/v1/categories", new { departmentId = legal.Id, name = "Contract" }, "name"),
        })
        {
            var problem = await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, path, body);
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"{path} {field}");
        }
    }

    [Fact]
    public async Task Staff_read_about_their_own_departments_only()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var manager = await world.AddAsync(Roles.Manager, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);
        await requester.OpenAsync(world.It);
        await requester.OpenAsync(world.Hr);

        var departments = await manager.Browser.GetAsync<PagedResult<ManagedDepartment>>("/api/v1/departments/overview");
        var teams = await manager.Browser.GetAsync<PagedResult<ManagedTeam>>("/api/v1/teams/overview?sort=name");
        var members = await manager.Browser.GetAsync<PagedResult<TeamMemberItem>>($"/api/v1/teams/{world.Desk.Id}/members");

        var it = Assert.Single(departments.Items);
        Assert.Equal((world.It.Id, 2, 1, 1), (it.Id, it.Teams, it.People, it.OpenTickets));
        Assert.Equal([world.Network.Id, world.Desk.Id], teams.Items.Select(t => t.Id));
        Assert.Equal((manager.Id, Roles.Manager, true), (members.Items[0].Id, members.Items[0].Role, members.Items[0].CountsAsStaff));
        Assert.Equal(HttpStatusCode.NotFound, await manager.Browser.StatusOfAsync($"/api/v1/departments/{world.Hr.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await manager.Browser.StatusOfAsync($"/api/v1/teams/{world.People.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await manager.Browser.StatusOfAsync($"/api/v1/teams/{world.People.Id}/members"));
        Assert.Empty((await manager.Browser.GetAsync<PagedResult<ManagedTeam>>($"/api/v1/teams/overview?departmentId={world.Hr.Id}")).Items);

        foreach (var path in new[] { "/api/v1/departments/overview", "/api/v1/teams/overview", $"/api/v1/teams/{world.Desk.Id}/members", "/api/v1/customers" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await requester.Browser.StatusOfAsync(path));
        }
    }

    [Fact]
    public async Task A_department_with_open_tickets_stays_until_they_are_moved()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.AddAsync(Roles.Agent, world.People);
        var ticket = await admin.OpenAsync(world.Hr);
        await admin.AddRuleAsync("Leave first", new { departmentId = world.Hr.Id, setPriority = "High" });
        await admin.AddPolicyAsync(world.Hr);
        await admin.Browser.SendAsync<object>(
            HttpMethod.Post, "/api/v1/saved-views", new { name = "HR", filter = new { departmentId = new[] { world.Hr.Id } } });
        var path = $"/api/v1/departments/{world.Hr.Id}";
        var off = new { name = "Human Resources", description = (string?)null, isActive = false, version = 1 };

        var impact = await admin.Browser.GetAsync<DepartmentImpact>($"{path}/impact");
        Assert.Equal((1, 1, 1, 1, 1), (impact.OpenTickets, impact.People, impact.WorkflowRules, impact.SlaPolicies, impact.SavedViews));
        Assert.Contains("1 open ticket", impact.Blocker, StringComparison.Ordinal);
        var problem = await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put, path, off);
        Assert.Equal(("department.in_use", impact.Blocker), (problem.GetProperty("code").GetString(), problem.GetProperty("detail").GetString()));

        await admin.Browser.SendAsync<object>(HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/assign", new { version = ticket.Version, departmentId = world.It.Id });
        var item = await admin.Browser.SendAsync<ManagedDepartment>(HttpMethod.Put, path, off);

        Assert.False(item.IsActive);
        Assert.Equal(["IT"], (await admin.Browser.GetAsync<List<DepartmentChoice>>("/api/v1/departments")).Select(d => d.Key));
        Assert.Empty((await admin.Browser.GetAsync<List<TeamItem>>($"/api/v1/teams?departmentId={world.Hr.Id}")));
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/tickets",
            new { subject = "Late", description = "x", departmentId = world.Hr.Id });
        Assert.Contains(
            (await admin.Browser.GetAsync<PagedResult<Application.Features.Automation.WorkflowRuleItem>>("/api/v1/workflow-rules")).Items,
            r => r.Problem?.Contains("no longer active", StringComparison.Ordinal) == true);
        Assert.Contains(new AuditChange("active", "yes", "no"), (await admin.LastAuditAsync(world.Hr.Id)).Changes);

        // Now IT is the last one.
        var last = await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put, $"/api/v1/departments/{world.It.Id}",
            new { name = "IT Support", isActive = false, version = 1 });
        Assert.Contains("open ticket", last.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.True((await admin.Browser.SendAsync<ManagedDepartment>(HttpMethod.Put, path,
            new { name = "People", description = "", isActive = true, version = 2 })).IsActive);
    }

    [Fact]
    public async Task The_last_active_department_stays()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.Browser.SendAsync<ManagedDepartment>(
            HttpMethod.Put, $"/api/v1/departments/{world.Hr.Id}", new { name = "HR", isActive = false, version = 1 });

        var problem = await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put,
            $"/api/v1/departments/{world.It.Id}", new { name = "IT", isActive = false, version = 1 });

        Assert.Contains("last active department", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    /// <summary>Tickets that are opened while a department closes arrive before it or are refused.</summary>
    [Fact]
    public async Task No_ticket_slips_into_a_department_that_is_being_closed()
    {
        for (var round = 0; round < 6; round++)
        {
            using var world = await TicketWorld.CreateAsync(factory);
            var admin = await world.AddAsync(Roles.Admin);

            var opening = Enumerable.Range(0, 8).Select(_ => Task.Run(
                async () =>
                {
                    using var response = await admin.Browser.PostAsync(
                        "/api/v1/tickets", new { subject = "Now", description = "x", departmentId = world.Hr.Id });
                    return response.StatusCode;
                },
                Cancellation)).ToList();
            await Task.Delay(round * 3, Cancellation);
            using var closing = await admin.Browser.SendAsync(
                HttpMethod.Put, $"/api/v1/departments/{world.Hr.Id}", new { name = "HR", isActive = false, version = 1 });
            var opened = (await Task.WhenAll(opening)).Count(status => status == HttpStatusCode.Created);

            Assert.True(
                closing.StatusCode == (opened == 0 ? HttpStatusCode.OK : HttpStatusCode.UnprocessableEntity),
                $"{opened} tickets, and closing gave {closing.StatusCode}");
        }
    }

    [Fact]
    public async Task Closing_a_team_says_who_loses_what_and_does_it()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var only = await world.AddAsync(Roles.Agent, world.Desk);
        var both = await world.AddAsync(Roles.Agent, world.Desk, world.Network);
        var inTeam = await admin.OpenForAsync(world.It, only, world.Desk);
        var theirs = await admin.OpenForAsync(world.It, only);
        var others = await admin.OpenForAsync(world.It, both);
        await world.AddExampleRuleAsync(admin);
        await admin.AddPolicyAsync(world.It, escalations: [new { kind = "Resolution", trigger = "Breached", teamId = world.Desk.Id }]);
        var path = $"/api/v1/teams/{world.Desk.Id}";
        var off = new { name = "Service Desk", isActive = false, version = 1 };

        var impact = await admin.Browser.GetAsync<TeamImpact>($"{path}/impact");
        Assert.Equal((1, 1, 1, 0, 1, 0),
            (impact.OpenTickets, impact.PeopleLosingDepartment, impact.TicketsReleased, impact.WorkflowRules, impact.Escalations, impact.SavedViews));
        await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put, path, off);

        await admin.Browser.SendAsync<object>(HttpMethod.Post, $"/api/v1/tickets/{inTeam.Id}/assign",
            new { version = inTeam.Version, teamId = world.Network.Id });
        Assert.Null((await admin.Browser.GetAsync<TeamImpact>($"{path}/impact")).Blocker);
        await admin.Browser.SendAsync<ManagedTeam>(HttpMethod.Put, path, off);

        Assert.Null((await admin.ReadAsync(theirs.Id)).Assignee);
        Assert.Equal(both.Id, (await admin.ReadAsync(others.Id)).Assignee?.Id);
        Assert.Equal(HttpStatusCode.NotFound, await only.Browser.StatusOfAsync($"/api/v1/tickets/{theirs.Id}"));
        Assert.Equal(HttpStatusCode.OK, await both.Browser.StatusOfAsync($"/api/v1/tickets/{theirs.Id}"));
        Assert.Contains(new AuditChange("ticketsReleased", null, "1"), (await admin.LastAuditAsync(world.Desk.Id)).Changes);

        // The other team is the last one, and would leave tickets that only administrators see.
        var problem = await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put,
            $"/api/v1/teams/{world.Network.Id}", new { name = "Network", isActive = false, version = 1 });
        Assert.Equal("team.in_use", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Membership_opens_and_closes_a_department()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await admin.OpenAsync(world.Hr);
        Assert.Equal(HttpStatusCode.NotFound, await agent.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}"));

        Assert.Equal(1, (await admin.JoinAsync(world.People, agent)).Members);
        Assert.Equal(1, (await admin.JoinAsync(world.People, agent)).Members);
        Assert.Equal(HttpStatusCode.OK, await agent.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}"));
        await admin.Browser.SendAsync<object>(HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/assign",
            new { version = ticket.Version, teamId = world.People.Id, assigneeId = agent.Id });
        Assert.Equal(
            new MemberImpact(LosesDepartment: true, TicketsReleased: 1),
            await admin.Browser.GetAsync<MemberImpact>($"/api/v1/teams/{world.People.Id}/members/{agent.Id}/impact"));

        Assert.Equal(0, (await admin.LeaveAsync(world.People, agent)).Members);
        await admin.LeaveAsync(world.People, agent);
        Assert.Equal(HttpStatusCode.NotFound, await agent.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}"));
        Assert.Null((await admin.ReadAsync(ticket.Id)).Assignee);

        var log = await admin.Browser.GetAsync<PagedResult<AuditLogItem>>($"/api/v1/admin/audit-log?entityId={world.People.Id}");
        Assert.Equal([AuditActions.TeamMemberRemoved, AuditActions.TeamMemberAdded], log.Items.Select(i => i.Action));
        Assert.Equal([new("member", agent.Name, null), new("ticketsReleased", null, "1")], log.Items[0].Changes);

        // A membership without a role that works on tickets would wait there and come alive one day.
        var requester = await world.AddAsync(Roles.Requester);
        await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put, $"/api/v1/teams/{world.Desk.Id}/members/{requester.Id}");
        var super = await world.AddAsync(Roles.SuperAdmin);
        await admin.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, $"/api/v1/teams/{world.Desk.Id}/members/{super.Id}");
    }

    [Fact]
    public async Task A_category_that_is_no_longer_active_stays_on_its_tickets()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It, more: new
        {
            subject = "Broken screen",
            description = "x",
            departmentId = world.It.Id,
            categoryId = world.Hardware.Id,
        });
        await admin.AddRuleAsync("Hardware", new { categoryId = world.Hardware.Id, setPriority = "High" });
        var path = $"/api/v1/categories/{world.Hardware.Id}";

        Assert.Equal(new CategoryImpact(1, 1, 0, 0), await admin.Browser.GetAsync<CategoryImpact>($"{path}/impact"));
        await admin.Browser.SendAsync<ManagedCategory>(HttpMethod.Put, path, new { name = "Devices", isActive = false, version = 1 });

        Assert.Equal("Devices", (await admin.ReadAsync(ticket.Id)).Category?.Name);
        Assert.Empty(await admin.Browser.GetAsync<List<CategoryItem>>($"/api/v1/categories?departmentId={world.It.Id}"));
        await admin.Browser.RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Put, path, new { name = "Late", isActive = true, version = 1 });
        Assert.Equal(
            [new("name", "Hardware", "Devices"), new("active", "yes", "no")], (await admin.LastAuditAsync(world.Hardware.Id)).Changes);
        var list = await admin.Browser.GetAsync<PagedResult<ManagedCategory>>($"/api/v1/categories/overview?departmentId={world.It.Id}&isActive=false");
        Assert.Equal((world.Hardware.Id, 1), (list.Items[0].Id, list.Items[0].OpenTickets));
    }

    [Fact]
    public async Task Another_time_zone_moves_the_deadlines_of_open_tickets()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.SuperAdmin);
        var hours = await admin.Browser.SendAsync<Application.Features.Sla.BusinessHoursItem>(HttpMethod.Post, "/api/v1/sla/business-hours", new
        {
            name = "Mornings",
            periods = Enum.GetNames<DayOfWeek>().Select(day => new { day, opensAt = "08:00:00", closesAt = "09:00:00" }),
        });
        // Several days of an hour each, so no time of day at which the test runs makes them equal.
        await admin.AddPolicyAsync(world.It, 300, 300, hours: hours.Id);
        var ticket = await admin.OpenAsync(world.It);
        var before = (await admin.ReadAsync(ticket.Id)).Sla!.Select(s => s.DueAt).ToList();
        var settings = await admin.Browser.GetAsync<OrganizationSettings>("/api/v1/admin/settings");
        Assert.Equal(("Europe/Belgrade", 1, 1), (settings.TimeZone, settings.OpenTickets, settings.Version));

        foreach (var wrong in new[] { "Mars/Olympus", "Central European Standard Time", "" })
        {
            await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Put, "/api/v1/admin/settings", new { timeZone = wrong, version = 1 });
        }

        var changed = await admin.Browser.SendAsync<OrganizationSettings>(
            HttpMethod.Put, "/api/v1/admin/settings", new { timeZone = "Asia/Tokyo", version = 1 });

        Assert.Equal(("Asia/Tokyo", 2), (changed.TimeZone, changed.Version));
        Assert.All((await admin.ReadAsync(ticket.Id)).Sla!.Zip(before), pair => Assert.NotEqual(pair.Second, pair.First.DueAt));
        Assert.Equal([new("timeZone", "Europe/Belgrade", "Asia/Tokyo")], (await admin.LastAuditAsync(world.Organization.Id)).Changes);
        await admin.Browser.RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Put, "/api/v1/admin/settings", new { timeZone = "UTC", version = 1 });
        var ordinary = await world.AddAsync(Roles.Admin);
        await ordinary.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/v1/admin/settings", new { timeZone = "UTC", version = 2 });
    }

    [Fact]
    public async Task Requesters_are_counted_by_what_the_caller_handles()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var one = await world.AddAsync(Roles.Requester);
        var two = await world.AddAsync(Roles.Requester);
        await one.OpenAsync(world.It);
        var done = await one.OpenAsync(world.It);
        await agent.Browser.SendAsync<object>(HttpMethod.Post, $"/api/v1/tickets/{done.Id}/status", new { version = done.Version, status = "Resolved" });
        await one.OpenAsync(world.Hr);
        await two.OpenAsync(world.Hr);
        // What the agent asks for elsewhere is not their customers' business.
        await agent.OpenAsync(world.Hr);

        var list = await agent.Browser.GetAsync<PagedResult<CustomerItem>>("/api/v1/customers");

        var customer = Assert.Single(list.Items);
        Assert.Equal((1, one.Id, 1, 2), (list.TotalCount, customer.Id, customer.OpenTickets, customer.Tickets));
        Assert.Empty((await agent.Browser.GetAsync<PagedResult<CustomerItem>>($"/api/v1/customers?search={two.Email}")).Items);
        var admin = await world.AddAsync(Roles.Admin);
        var all = await admin.Browser.GetAsync<PagedResult<CustomerItem>>("/api/v1/customers?sort=-tickets,name");
        Assert.Equal([one.Id, agent.Id, two.Id], all.Items.Select(c => c.Id));
        await agent.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, "/api/v1/customers?sort=isActive");
    }
}
