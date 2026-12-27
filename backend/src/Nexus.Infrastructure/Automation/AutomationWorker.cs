using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Application.Features.Automation;

namespace Nexus.Infrastructure.Automation;

/// <summary>
/// Looks for work at a fixed interval. Several instances can do so at once, because every piece of work is
/// claimed in the database. A failure, such as a database that is down, ends the pass and not the job.
/// </summary>
internal sealed partial class AutomationWorker(
    IServiceScopeFactory scopeFactory, IOptions<AutomationOptions> options, ILogger<AutomationWorker> logger) : BackgroundService
{
    private readonly HashSet<string> failing = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled();
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.IntervalSeconds));

        try
        {
            do
            {
                await RunAsync<SlaMonitor>("SLA monitor", (monitor, ct) => monitor.RunAsync(ct), stoppingToken);
                await RunAsync<AutomationRunner>("automation runner", (runner, ct) => runner.RunNextAsync(ct), stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down. What was not committed is rolled back and found again by the next instance.
        }
    }

    /// <summary>Repeats one job until it has nothing left. The two jobs do not depend on each other's success.</summary>
    private async Task RunAsync<TJob>(
        string name, Func<TJob, CancellationToken, Task<bool>> run, CancellationToken stoppingToken)
        where TJob : notnull
    {
        try
        {
            bool hasMore;

            do
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                hasMore = await run(scope.ServiceProvider.GetRequiredService<TJob>(), stoppingToken);
            }
            while (hasMore);

            if (failing.Remove(name))
            {
                LogRecovered(name);
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // Said once per outage, not every few seconds.
            if (failing.Add(name))
            {
                LogFailed(exception, name);
            }
        }
    }

    [LoggerMessage(LogLevel.Information, "Automation is switched off for this instance")]
    private partial void LogDisabled();

    [LoggerMessage(LogLevel.Error, "The {Job} failed and will be tried again until it succeeds")]
    private partial void LogFailed(Exception exception, string job);

    [LoggerMessage(LogLevel.Information, "The {Job} works again")]
    private partial void LogRecovered(string job);
}
