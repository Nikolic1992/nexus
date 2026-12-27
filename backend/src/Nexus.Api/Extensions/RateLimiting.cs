using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Nexus.Api.Authorization;

namespace Nexus.Api.Extensions;

/// <summary>Counters are per instance, so N instances allow N times as many.</summary>
internal static class RateLimiting
{
    /// <summary>
    /// Password attempts per network address. Guessing one account from many addresses is stopped by the
    /// account lockout instead.
    /// </summary>
    public const string CredentialsPolicy = "credentials";

    /// <summary>
    /// Exports that one person runs at the same time. Each occupies a database connection until the last
    /// row is sent, however slowly the other side reads.
    /// </summary>
    public const string ExportsPolicy = "exports";

    private const int ExportsAtOnce = 2;

    // An office shares one address, so this has to leave room for a whole team signing in at nine o'clock.
    private const int DefaultAttemptsPerMinute = 30;

    public static void AddRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var limit = configuration.GetValue("RateLimiting:CredentialAttemptsPerMinute", DefaultAttemptsPerMinute);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? retryAfter
                    : TimeSpan.FromMinutes(1);
                context.HttpContext.Response.Headers.RetryAfter =
                    Math.Max(1, Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };

            options.AddPolicy(CredentialsPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                PartitionKey(context.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) }));
            options.AddPolicy(ExportsPolicy, context => RateLimitPartition.GetConcurrencyLimiter(
                context.User.FindFirstValue(NexusClaims.Subject) ?? "",
                _ => new ConcurrencyLimiterOptions { PermitLimit = ExportsAtOnce }));
        });
    }

    internal static string PartitionKey(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        // One IPv6 customer usually controls a whole /64, so counting single addresses would limit nothing.
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8))
            : address.ToString();
    }
}
