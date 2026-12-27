using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Api.Authorization;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Auth;

/// <summary>
/// What each endpoint asks for, written down a second time. A new endpoint, or one that asks for less than
/// before, fails here until somebody changes this list on purpose.
/// </summary>
public sealed partial class EndpointAccessTests(NexusApiFactory factory)
{
    private const string SignedIn = "signed in";

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["GET admin/audit-log"] = Permissions.AuditRead,
        ["GET admin/failed-work"] = Permissions.OperationsManage,
        ["POST admin/failed-work/retry"] = Permissions.OperationsManage,
        ["GET admin/settings"] = Permissions.SettingsManage,
        ["PUT admin/settings"] = Permissions.SettingsManage,
        ["GET articles"] = SignedIn,
        ["GET articles/{id}"] = SignedIn,
        ["GET articles/suggestions"] = SignedIn,
        ["GET articles/abilities"] = SignedIn,
        ["POST articles"] = Permissions.KnowledgeManage,
        ["PUT articles/{id}"] = Permissions.KnowledgeManage,
        ["DELETE articles/{id}"] = Permissions.KnowledgeManage,
        ["POST tickets/{ticketId}/attachments"] = Permissions.TicketsRead,
        ["GET attachments/{id}"] = Permissions.TicketsRead,
        ["POST auth/logout-everywhere"] = SignedIn,
        ["POST auth/change-password"] = SignedIn,
        ["GET auth/me"] = SignedIn,
        ["PATCH auth/me"] = SignedIn,
        ["GET categories/overview"] = Permissions.DepartmentsManage,
        ["GET categories/{id}"] = Permissions.DepartmentsManage,
        ["GET categories/{id}/impact"] = Permissions.DepartmentsManage,
        ["POST categories"] = Permissions.DepartmentsManage,
        ["PUT categories/{id}"] = Permissions.DepartmentsManage,
        ["GET dashboard/summary"] = Permissions.TicketsRead,
        ["GET dashboard/trends"] = Permissions.TicketsRead,
        ["GET dashboard/breakdowns"] = Permissions.TicketsRead,
        ["GET dashboard/performance"] = $"{Permissions.ReportsRead} + {Permissions.TicketsRead}",
        ["GET dashboard/workload"] = Permissions.TicketsRead,
        ["GET dashboard/activity"] = Permissions.TicketsRead,
        ["GET departments/overview"] = Permissions.TicketsUpdate,
        ["GET departments/{id}"] = Permissions.TicketsUpdate,
        ["GET departments/{id}/impact"] = Permissions.DepartmentsManage,
        ["POST departments"] = Permissions.DepartmentsManage,
        ["PUT departments/{id}"] = Permissions.DepartmentsManage,
        ["GET departments"] = SignedIn,
        ["GET teams"] = SignedIn,
        ["GET categories"] = SignedIn,
        ["GET tags"] = Permissions.TicketsRead,
        ["GET assignees"] = Permissions.TicketsAssign,
        ["GET requesters"] = Permissions.TicketsUpdate,
        ["GET customers"] = Permissions.TicketsUpdate,
        ["GET notifications"] = SignedIn,
        ["GET notifications/unread-count"] = SignedIn,
        ["POST notifications/{id}/read"] = SignedIn,
        ["POST notifications/read-all"] = SignedIn,
        ["GET notifications/preferences"] = SignedIn,
        ["PUT notifications/preferences"] = SignedIn,
        ["GET queues"] = Permissions.TicketsRead,
        ["GET reports/service"] = Permissions.ReportsRead,
        ["GET reports/agents"] = Permissions.ReportsRead,
        ["GET reports/trends"] = Permissions.ReportsRead,
        ["GET roles"] = Permissions.UsersManage,
        ["PUT roles/{name}"] = $"{Permissions.SettingsManage} + {Permissions.UsersManage}",
        ["GET saved-views"] = Permissions.TicketsRead,
        ["POST saved-views"] = Permissions.TicketsRead,
        ["PUT saved-views/{id}"] = Permissions.TicketsRead,
        ["DELETE saved-views/{id}"] = Permissions.TicketsRead,
        ["GET sla/policies"] = Permissions.SlaManage,
        ["GET sla/policies/{id}"] = Permissions.SlaManage,
        ["POST sla/policies"] = Permissions.SlaManage,
        ["PUT sla/policies/{id}"] = Permissions.SlaManage,
        ["DELETE sla/policies/{id}"] = Permissions.SlaManage,
        ["GET sla/business-hours"] = Permissions.SlaManage,
        ["GET sla/business-hours/{id}"] = Permissions.SlaManage,
        ["POST sla/business-hours"] = Permissions.SlaManage,
        ["PUT sla/business-hours/{id}"] = Permissions.SlaManage,
        ["DELETE sla/business-hours/{id}"] = Permissions.SlaManage,
        ["POST sla/business-hours/{id}/holidays"] = Permissions.SlaManage,
        ["DELETE sla/business-hours/{id}/holidays/{holidayId}"] = Permissions.SlaManage,
        ["GET teams/overview"] = Permissions.TicketsUpdate,
        ["GET teams/{id}"] = Permissions.TicketsUpdate,
        ["GET teams/{id}/impact"] = Permissions.DepartmentsManage,
        ["POST teams"] = Permissions.DepartmentsManage,
        ["PUT teams/{id}"] = Permissions.DepartmentsManage,
        ["GET teams/{id}/members"] = Permissions.TicketsUpdate,
        ["GET teams/{id}/members/{userId}/impact"] = Permissions.DepartmentsManage,
        ["PUT teams/{id}/members/{userId}"] = Permissions.DepartmentsManage,
        ["DELETE teams/{id}/members/{userId}"] = Permissions.DepartmentsManage,
        ["GET tickets"] = Permissions.TicketsRead,
        ["GET tickets/export"] = Permissions.TicketsRead,
        ["POST tickets/export"] = Permissions.TicketsRead,
        ["POST tickets/bulk"] = Permissions.TicketsRead,
        ["GET tickets/{id}"] = Permissions.TicketsRead,
        ["POST tickets"] = Permissions.TicketsCreate,
        ["PATCH tickets/{id}"] = Permissions.TicketsUpdate,
        ["POST tickets/{id}/assign"] = Permissions.TicketsAssign,
        ["POST tickets/{id}/status"] = Permissions.TicketsRead,
        ["DELETE tickets/{id}"] = Permissions.TicketsDelete,
        ["GET tickets/{id}/comments"] = Permissions.TicketsRead,
        ["GET tickets/{id}/colleagues"] = Permissions.TicketsRead,
        ["POST tickets/{id}/comments"] = Permissions.TicketsRead,
        ["GET tickets/{id}/history"] = Permissions.TicketsRead,
        ["PUT tickets/{id}/watch"] = Permissions.TicketsRead,
        ["DELETE tickets/{id}/watch"] = Permissions.TicketsRead,
        ["POST tickets/{id}/related"] = Permissions.TicketsUpdate,
        ["DELETE tickets/{id}/related/{relatedId}"] = Permissions.TicketsUpdate,
        ["GET users"] = Permissions.UsersManage,
        ["GET users/{id}"] = Permissions.UsersManage,
        ["GET users/{id}/impact"] = Permissions.UsersManage,
        ["PUT users/{id}"] = Permissions.UsersManage,
        ["GET workflow-rules"] = Permissions.SlaManage,
        ["GET workflow-rules/{id}"] = Permissions.SlaManage,
        ["POST workflow-rules"] = Permissions.SlaManage,
        ["PUT workflow-rules/{id}"] = Permissions.SlaManage,
        ["DELETE workflow-rules/{id}"] = Permissions.SlaManage,
        ["GET workflow-rules/{id}/executions"] = Permissions.SlaManage,
    };

    [Fact]
    public void Every_endpoint_asks_for_what_the_list_says()
    {
        var actual = Endpoints()
            .Where(e => e.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(e => $"{e.Name}: {string.Join(" + ", PermissionsOf(e.Endpoint).DefaultIfEmpty(SignedIn))}")
            .Order(StringComparer.Ordinal);

        Assert.Equal(Expected.Select(e => $"{e.Key}: {e.Value}").Order(StringComparer.Ordinal), actual);
    }

    [Fact]
    public async Task Nobody_gets_in_without_a_session()
    {
        using var stranger = new BrowserClient(factory);

        foreach (var name in Expected.Keys)
        {
            using var response = await CallAsync(stranger, name);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{name}: {response.StatusCode}");
        }
    }

    /// <summary>
    /// With identifiers that lead nowhere and bodies without content, so that nothing changes: whoever may
    /// use the endpoint gets past the door, and finds nothing behind it.
    /// </summary>
    [Theory]
    [InlineData(Roles.Requester)]
    [InlineData(Roles.Agent)]
    [InlineData(Roles.Manager)]
    [InlineData(Roles.Admin)]
    [InlineData(Roles.SuperAdmin)]
    public async Task A_role_gets_past_the_door_only_with_the_permissions(string role)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var person = await world.AddAsync(role);
        var held = (await person.Browser.GetAsync<CurrentUserPermissions>("/api/v1/auth/me")).Permissions;
        Assert.NotEmpty(held);

        foreach (var (name, needed) in Expected.Where(e => e.Value != SignedIn))
        {
            using var response = await CallAsync(person.Browser, name);
            var may = needed.Split(" + ").All(held.Contains);

            Assert.True(
                may == (response.StatusCode != HttpStatusCode.Forbidden) && (int)response.StatusCode < 500,
                $"{role}, {name}: {response.StatusCode}");
        }
    }

    private IEnumerable<(string Name, RouteEndpoint Endpoint)> Endpoints() =>
        from endpoint in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        where endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not null
        let route = Constraint().Replace(endpoint.RoutePattern.RawText!, "}")
        where route.StartsWith("api/v1/", StringComparison.Ordinal)
        from method in endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods
        select ($"{method} {route["api/v1/".Length..]}", endpoint);

    private static IEnumerable<string> PermissionsOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<HasPermissionAttribute>().Select(a => a.Permission).Order(StringComparer.Ordinal);

    private static Task<HttpResponseMessage> CallAsync(BrowserClient browser, string name)
    {
        var (method, route) = (name.Split(' ')[0], name.Split(' ')[1]);
        var path = Placeholder().Replace(route, _ => Guid.NewGuid().ToString());
        // An upload in any other form is refused before anybody asks who sent it.
        object? body = method is "GET" or "DELETE" ? null
            : route.EndsWith("/attachments", StringComparison.Ordinal) ? Person.FileForm("a.txt", "x"u8.ToArray())
            : new { };
        return browser.SendAsync(new HttpMethod(method), $"/api/v1/{path}", body);
    }

    private sealed record CurrentUserPermissions(IReadOnlyList<string> Permissions);

    [GeneratedRegex(@":guid\}")]
    private static partial Regex Constraint();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Placeholder();
}
