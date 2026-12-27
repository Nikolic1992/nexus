using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Nexus.Application.Common;

/// <summary>
/// What NEXUS reports about itself besides requests and queries. These are the types of .NET that
/// OpenTelemetry collects. Without a listener they cost next to nothing.
/// </summary>
public static class NexusTelemetry
{
    public const string Name = "Nexus";

    private static readonly Meter Meter = new(Name);

    private static readonly Counter<long> Done = Meter.CreateCounter<long>(
        "nexus.work.done", unit: "{item}", description: "Queued work that was carried out.");

    private static readonly Counter<long> Failed = Meter.CreateCounter<long>(
        "nexus.work.failed", unit: "{attempt}", description: "Attempts that failed, and whether it was the last one.");

    private static readonly Histogram<double> Delay = Meter.CreateHistogram<double>(
        "nexus.work.delay", unit: "s", description: "From the event until the work was done.");

    private static readonly Counter<long> Removed = Meter.CreateCounter<long>(
        "nexus.cleanup.removed", unit: "{row}", description: "Rows that nobody needs any more.");

    public static ActivitySource Source { get; } = new(Name);

    internal static void WorkDone(string queue, TimeSpan delay)
    {
        var tag = new KeyValuePair<string, object?>("queue", queue);
        Done.Add(1, tag);
        Delay.Record(delay.TotalSeconds, tag);
    }

    internal static void WorkFailed(string queue, bool isLast) => Failed.Add(1, new("queue", queue), new("given_up", isLast));

    public static void RowsRemoved(string table, int count) => Removed.Add(count, new KeyValuePair<string, object?>("table", table));
}
