using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Nexus.Infrastructure.Automation;

/// <summary>
/// Looks for work at a fixed interval. Several instances can do so at once, because every piece of work is
/// claimed in the database. A failure, such as a database that is down, ends the pass and not the job.
/// </summary>
internal abstract partial class PollingWorker(
    IServiceScopeFactory scopeFactory, IOptions<AutomationOptions> options, TimeSpan interval, ILogger logger) : BackgroundService
{
    private readonly HashSet<string> failing = [];

    protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger, GetType().Name);
            return;
        }

        using var timer = new PeriodicTimer(interval);

        try
        {
            do
            {
                await RunPassAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down. What was not committed is rolled back and found again by the next instance.
        }
    }

    protected abstract Task RunPassAsync(CancellationToken stoppingToken);

    /// <summary>
    /// Repeats one job until it has nothing left. The jobs of a pass do not depend on each other's success.
    /// </summary>
    protected async Task RunAsync<TJob>(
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
                LogRecovered(logger, name);
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // Said once per outage, not every few seconds.
            if (failing.Add(name))
            {
                LogFailed(logger, exception, name);
            }
        }
    }

    [LoggerMessage(LogLevel.Information, "The {Worker} is switched off for this instance")]
    private static partial void LogDisabled(ILogger logger, string worker);

    [LoggerMessage(LogLevel.Error, "The {Job} failed and will be tried again until it succeeds")]
    private static partial void LogFailed(ILogger logger, Exception exception, string job);

    [LoggerMessage(LogLevel.Information, "The {Job} works again")]
    private static partial void LogRecovered(ILogger logger, string job);
}
