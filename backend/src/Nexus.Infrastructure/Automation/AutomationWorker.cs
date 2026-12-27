using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Application.Features.Automation;
using Nexus.Application.Features.Messaging;

namespace Nexus.Infrastructure.Automation;

/// <summary>Deadlines, escalations and workflow rules.</summary>
internal sealed class AutomationWorker(
    IServiceScopeFactory scopeFactory, IOptions<AutomationOptions> options, ILogger<AutomationWorker> logger)
    : PollingWorker(scopeFactory, options, TimeSpan.FromSeconds(options.Value.IntervalSeconds), logger)
{
    protected override async Task RunPassAsync(CancellationToken stoppingToken)
    {
        await RunAsync<SlaMonitor>("SLA monitor", (monitor, ct) => monitor.RunAsync(ct), stoppingToken);
        await RunAsync<AutomationRunner>("automation runner", (runner, ct) => runner.RunNextAsync(ct), stoppingToken);
    }
}

/// <summary>Delivers events to those who have to hear about them.</summary>
internal sealed class OutboxWorker(
    IServiceScopeFactory scopeFactory, IOptions<AutomationOptions> options, ILogger<OutboxWorker> logger)
    : PollingWorker(scopeFactory, options, TimeSpan.FromSeconds(options.Value.IntervalSeconds), logger)
{
    protected override Task RunPassAsync(CancellationToken stoppingToken) =>
        RunAsync<OutboxDispatcher>("outbox dispatcher", (dispatcher, ct) => dispatcher.RunNextAsync(ct), stoppingToken);
}

/// <summary>Removes rows that have served their purpose.</summary>
internal sealed class CleanupWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<AutomationOptions> options,
    IOptions<CleanupOptions> cleanup,
    ILogger<CleanupWorker> logger)
    : PollingWorker(scopeFactory, options, TimeSpan.FromMinutes(cleanup.Value.IntervalMinutes), logger)
{
    protected override Task RunPassAsync(CancellationToken stoppingToken) =>
        RunAsync<CleanupJob>("clean-up", (job, ct) => job.RunAsync(ct), stoppingToken);
}
