using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Automation;
using Nexus.Application.Features.Messaging;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Sla;

/// <summary>Shorthand for policies, hours and rules, and for time that has to pass.</summary>
internal static class SlaWorld
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] Days = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    /// <summary>Hours without a break, so that results do not depend on when the tests run.</summary>
    public static Task<BusinessHoursItem> AddHoursAsync(this Person admin, string name = "Always") =>
        admin.Browser.SendAsync<BusinessHoursItem>(HttpMethod.Post, "/api/v1/sla/business-hours", new { name, periods = Around() });

    public static object[] Around() =>
        [.. Days.Select(day => new { day, opensAt = "00:00:00", closesAt = "00:00:00" })];

    public static async Task<SlaPolicyItem> AddPolicyAsync(
        this Person admin,
        Department? department = null,
        int? firstResponse = 60,
        int? resolution = 240,
        object[]? escalations = null,
        Guid? hours = null) =>
        await admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Post, "/api/v1/sla/policies", new
        {
            name = $"Policy {Guid.NewGuid():N}",
            departmentId = department?.Id,
            businessHoursId = hours ?? (await admin.AddHoursAsync($"Always {Guid.NewGuid():N}")).Id,
            warningPercent = 80,
            targets = Enum.GetNames<TicketPriority>()
                .Select(priority => new { priority, firstResponseMinutes = firstResponse, resolutionMinutes = resolution }),
            escalations = escalations ?? [],
        });

    public static Task<WorkflowRuleItem> AddRuleAsync(this Person admin, string name, object terms) =>
        admin.Browser.SendAsync<WorkflowRuleItem>(HttpMethod.Post, "/api/v1/workflow-rules", RuleBody(name, terms));

    public static Dictionary<string, object?> RuleBody(string name, object terms, int position = 1)
    {
        var body = terms.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(terms));
        body.TryAdd("name", name);
        body.TryAdd("isActive", true);
        body.TryAdd("position", position);
        return body;
    }

    /// <summary>The example of the specification: critical tickets of IT go to the escalation team.</summary>
    public static Task<WorkflowRuleItem> AddExampleRuleAsync(this TicketWorld world, Person admin) =>
        admin.AddRuleAsync("Critical IT tickets", new { departmentId = world.It.Id, priorities = new[] { "Critical" }, teamId = world.Network.Id });

    public static Task<TicketDetail> OpenCriticalAsync(this Person person, Department department) =>
        person.OpenAsync(department, more: new
        {
            subject = "Everything is down",
            description = "Nobody can work.",
            departmentId = department.Id,
            priority = "Critical",
        });

    /// <summary>
    /// Lets time pass for the targets of one ticket, by moving their past back. Other tests share the
    /// database, and a clock that runs ahead would make their tickets late as well.
    /// </summary>
    public static Task<int> AgeAsync(this TicketWorld world, Guid ticketId, TimeSpan age) => world.Host.WithDbAsync(db =>
        db.Database.ExecuteSqlAsync(
            $"""
            UPDATE nexus.sla_tracking SET running_since = running_since - {age}, warn_at = warn_at - {age}, due_at = due_at - {age}
            WHERE ticket_id = {ticketId} AND completed_at IS NULL AND breached_at IS NULL
            """,
            Cancellation));

    /// <summary>Does what the background jobs of one instance do in one pass.</summary>
    public static async Task RunJobsAsync(this WebApplicationFactory<Program> host)
    {
        while (await RunAsync<SlaMonitor>(host, job => job.RunAsync(Cancellation)))
        {
        }

        while (await RunAsync<AutomationRunner>(host, job => job.RunNextAsync(Cancellation)))
        {
        }
    }

    /// <summary>Delivers all messages that are due.</summary>
    public static async Task DeliverAsync(this WebApplicationFactory<Program> host)
    {
        while (await RunAsync<OutboxDispatcher>(host, job => job.RunNextAsync(Cancellation)))
        {
        }
    }

    public static async Task<bool> RunAsync<TJob>(this WebApplicationFactory<Program> host, Func<TJob, Task<bool>> run)
        where TJob : notnull
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<TJob>());
    }

    /// <summary>
    /// An instance on the same database whose background jobs run, as in production. Started here, because
    /// a factory whose first use comes from several threads starts several instances and stops only one.
    /// </summary>
    public static WebApplicationFactory<Program> WithJobs(this NexusApiFactory factory, Action<IServiceCollection>? services = null)
    {
        var host = factory.WithWebHostBuilder(b => b
            .UseSetting("Automation:Enabled", "true")
            .UseSetting("Automation:IntervalSeconds", "1")
            .ConfigureTestServices(services ?? (_ => { })));
        _ = host.Services;
        return host;
    }

    public static async Task<List<TicketHistoryItem>> HistoryAsync(this Person person, Guid ticketId) =>
        [.. (await person.Browser.GetAsync<PagedResult<TicketHistoryItem>>($"/api/v1/tickets/{ticketId}/history?pageSize=100")).Items];

    public static async Task EventuallyAsync(Func<Task<bool>> condition, string what)
    {
        for (var i = 0; i < 150; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100, Cancellation);
        }

        Assert.Fail($"Waited in vain for: {what}");
    }
}
