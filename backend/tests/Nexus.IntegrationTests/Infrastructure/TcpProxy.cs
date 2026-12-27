using System.Net;
using System.Net.Sockets;

namespace Nexus.IntegrationTests.Infrastructure;

/// <summary>Stands between NEXUS and a server, so that a test can take the server away and bring it back.</summary>
internal sealed class TcpProxy : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly List<TcpClient> connections = [];
    private readonly Task accepting;
    private readonly string host;
    private readonly int port;

    private volatile State state;
    private int refused;

    public TcpProxy(string host, int port)
    {
        (this.host, this.port) = (host, port);
        listener.Start();
        accepting = AcceptAsync();
    }

    private enum State
    {
        Open,

        /// <summary>The server is down: connections break, and new ones as well.</summary>
        Cut,

        /// <summary>The server hangs or the network swallows everything: connections stay, answers do not come.</summary>
        Silent,
    }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>Connections that were tried while the server was away.</summary>
    public int Refused => refused;

    public void Cut()
    {
        state = State.Cut;
        CloseAll();
    }

    public void Silence() => state = State.Silent;

    /// <summary>What was swallowed is gone, so connections start again.</summary>
    public void Restore()
    {
        CloseAll();
        state = State.Open;
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        listener.Stop();
        CloseAll();
        await accepting;
        stop.Dispose();
    }

    private void CloseAll()
    {
        lock (connections)
        {
            connections.ForEach(c => c.Dispose());
            connections.Clear();
        }
    }

    private async Task AcceptAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await listener.AcceptTcpClientAsync(stop.Token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        if (state == State.Cut)
        {
            Interlocked.Increment(ref refused);
            client.Dispose();
            return;
        }

        var server = new TcpClient();

        lock (connections)
        {
            connections.AddRange([client, server]);
        }

        try
        {
            await server.ConnectAsync(host, port, stop.Token);
            await Task.WhenAny(PumpAsync(client, server), PumpAsync(server, client));
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
            // Cut, or the test is over.
        }
        finally
        {
            client.Dispose();
            server.Dispose();
        }
    }

    private async Task PumpAsync(TcpClient from, TcpClient to)
    {
        var buffer = new byte[16 * 1024];

        try
        {
            while (await from.GetStream().ReadAsync(buffer, stop.Token) is > 0 and var length)
            {
                if (state != State.Silent)
                {
                    await to.GetStream().WriteAsync(buffer.AsMemory(0, length), stop.Token);
                }
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
            // Cut, or the test is over.
        }
    }
}
