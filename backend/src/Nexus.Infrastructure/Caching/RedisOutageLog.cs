using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Nexus.Infrastructure.Caching;

/// <summary>
/// Says once that Redis is gone and once that it is back. Every single failure in between would otherwise be
/// an error with a stack trace, several for each request, and fill the disk during an outage that nobody else
/// notices. <see cref="IsNoise"/> tells the logger which entries those are.
/// </summary>
public sealed partial class RedisOutageLog(ILogger<RedisOutageLog> logger)
{
    private int isAway;

    /// <summary>What the cache reports when Redis does not answer. Its other errors remain worth reading.</summary>
    public static bool IsNoise(string? sourceContext, Exception? exception) =>
        exception is RedisException or RedisTimeoutException
        && sourceContext?.StartsWith("Microsoft.Extensions.Caching.Hybrid", StringComparison.Ordinal) == true;

    internal void Watch(IConnectionMultiplexer redis)
    {
        if (!redis.IsConnected)
        {
            isAway = 1;
            LogAway(ConnectionFailureType.UnableToConnect);
        }

        redis.ConnectionFailed += (_, failure) =>
        {
            if (Interlocked.Exchange(ref isAway, 1) == 0)
            {
                LogAway(failure.FailureType);
            }
        };
        redis.ConnectionRestored += (_, _) =>
        {
            if (Interlocked.Exchange(ref isAway, 0) == 1)
            {
                LogBack();
            }
        };
    }

    [LoggerMessage(LogLevel.Error, "Redis cannot be reached ({Reason}). Everything keeps working without the cache, only slower")]
    private partial void LogAway(ConnectionFailureType reason);

    [LoggerMessage(LogLevel.Information, "Redis can be reached again")]
    private partial void LogBack();
}
