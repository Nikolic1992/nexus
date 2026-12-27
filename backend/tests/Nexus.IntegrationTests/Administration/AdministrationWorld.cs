using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Audit;
using Nexus.Domain.Entities;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Administration;

/// <summary>Shorthand for what administrators do.</summary>
internal static class AdministrationWorld
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static Task<UserItem> UserAsync(this Person admin, Guid id) => admin.Browser.GetAsync<UserItem>($"/api/v1/users/{id}");

    public static async Task<UserItem> ChangeUserAsync(this Person admin, Guid id, string role, bool isActive = true) =>
        await admin.Browser.SendAsync<UserItem>(
            HttpMethod.Put, $"/api/v1/users/{id}", new { role, isActive, version = (await admin.UserAsync(id)).Version });

    public static async Task<HttpStatusCode> TryChangeUserAsync(
        this Person admin, Guid id, string role, bool isActive = true, int version = 1)
    {
        using var response = await admin.Browser.SendAsync(HttpMethod.Put, $"/api/v1/users/{id}", new { role, isActive, version });
        return response.StatusCode;
    }

    public static async Task<RoleItem> RoleAsync(this Person admin, string name) =>
        (await admin.Browser.GetAsync<List<RoleItem>>("/api/v1/roles")).Single(r => r.Name == name);

    public static async Task<RoleItem> ChangeRoleAsync(this Person admin, string name, params string[] permissions) =>
        await admin.Browser.SendAsync<RoleItem>(
            HttpMethod.Put, $"/api/v1/roles/{name}", new { permissions, version = (await admin.RoleAsync(name)).Version });

    public static Task<ManagedTeam> TeamAsync(this Person admin, Team team) =>
        admin.Browser.GetAsync<ManagedTeam>($"/api/v1/teams/{team.Id}");

    public static Task<ManagedTeam> JoinAsync(this Person admin, Team team, Person person) =>
        admin.Browser.SendAsync<ManagedTeam>(HttpMethod.Put, $"/api/v1/teams/{team.Id}/members/{person.Id}");

    public static Task<ManagedTeam> LeaveAsync(this Person admin, Team team, Person person) =>
        admin.Browser.SendAsync<ManagedTeam>(HttpMethod.Delete, $"/api/v1/teams/{team.Id}/members/{person.Id}");

    /// <summary>Opens a ticket that this person has.</summary>
    public static Task<Application.Features.Tickets.TicketDetail> OpenForAsync(
        this Person admin, Department department, Person assignee, Team? team = null) =>
        admin.OpenAsync(department, more: new
        {
            subject = "Printer is on fire",
            description = "It happened this morning.",
            departmentId = department.Id,
            teamId = team?.Id,
            assigneeId = assignee.Id,
        });

    public static async Task<AuditLogItem> LastAuditAsync(this Person admin, Guid entityId) =>
        (await admin.Browser.GetAsync<PagedResult<AuditLogItem>>($"/api/v1/admin/audit-log?entityId={entityId}")).Items[0];

    /// <summary>
    /// Another instance on the same database and Redis, with the same person signed in. Started here, before
    /// several threads use it.
    /// </summary>
    public static BrowserClient On(this Person person, WebApplicationFactory<Program> instance)
    {
        _ = instance.Services;
        return new BrowserClient(instance) { AccessToken = person.Browser.AccessToken, RefreshToken = person.Browser.RefreshToken };
    }

    /// <summary>The row, for checking what the API would not show.</summary>
    public static Task<int> CountTicketsOfAsync(this TicketWorld world, Person person) => world.Host.WithDbAsync(db =>
        db.Tickets.CountAsync(t => t.AssigneeId == person.Id, Cancellation));
}
