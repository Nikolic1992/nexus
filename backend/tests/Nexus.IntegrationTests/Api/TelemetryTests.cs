using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;
using OpenTelemetry.Trace;

namespace Nexus.IntegrationTests.Api;

public sealed class TelemetryTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void Nothing_is_collected_without_a_collector() => Assert.Null(factory.Services.GetService<TracerProvider>());

    [Fact]
    public async Task A_collector_gets_requests_queries_and_background_work_but_not_the_idle_polling()
    {
        await using var collector = new Collector();

        await using (var host = factory.WithWebHostBuilder(b => b
            .UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", collector.Address)
            .UseSetting("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf")
            .UseSetting("Automation:Enabled", "true")
            .UseSetting("Automation:IntervalSeconds", "1")))
        {
            using var world = await TicketWorld.CreateAsync(host);
            var person = await world.AddAsync(Roles.Requester);
            var ticket = await person.OpenAsync(world.It, "Confidential subject");
            await SlaWorld.EventuallyAsync(
                async () => await factory.WithDbAsync(db => Task.FromResult(db.AuditLog.Any(a => a.EntityId == ticket.Id))), "the outbox");
            // Polls a few more times with nothing to do.
            await Task.Delay(2_500, Cancellation);
        }

        // Metrics are sent once a minute, and once more when the host ends. The host disposes of itself on the
        // thread of Program, so it can still be sending when the line above has returned.
        await SlaWorld.EventuallyAsync(
            () => Task.FromResult(collector.Received("/v1/metrics").Contains("nexus.work.done", StringComparison.Ordinal)
                && collector.Received("/v1/traces").Contains("OutboxMessage process", StringComparison.Ordinal)),
            "the last traces and metrics");

        var (traces, metrics) = (collector.Received("/v1/traces"), collector.Received("/v1/metrics"));
        Assert.Contains("api/v1/tickets", traces, StringComparison.Ordinal);
        Assert.Contains("INSERT INTO nexus.tickets", traces, StringComparison.Ordinal);
        Assert.Contains("OutboxMessage process", traces, StringComparison.Ordinal);
        Assert.Contains("nexus.work.done", metrics, StringComparison.Ordinal);
        Assert.Contains("http.server.request.duration", metrics, StringComparison.Ordinal);
        Assert.DoesNotContain("SKIP LOCKED", traces, StringComparison.Ordinal);
        // Queries are sent without their values.
        Assert.DoesNotContain("Confidential subject", traces, StringComparison.Ordinal);
    }

    /// <summary>Accepts whatever it is sent. Names and texts are readable in the binary format.</summary>
    private sealed class Collector : IAsyncDisposable
    {
        private readonly HttpListener listener = new();
        private readonly ConcurrentQueue<(string Path, string Body)> requests = [];
        private readonly Task serving;

        public Collector()
        {
            using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                Address = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
            }

            listener.Prefixes.Add($"{Address}/");
            listener.Start();
            serving = ServeAsync();
        }

        public string Address { get; }

        public string Received(string path) => string.Concat(requests.Where(r => r.Path == path).Select(r => r.Body));

        public async ValueTask DisposeAsync()
        {
            listener.Close();
            await serving;
        }

        private async Task ServeAsync()
        {
            while (true)
            {
                try
                {
                    var context = await listener.GetContextAsync();
                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    requests.Enqueue((context.Request.Url!.AbsolutePath, await reader.ReadToEndAsync(CancellationToken.None)));
                    context.Response.Close();
                }
                catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }
            }
        }
    }
}
