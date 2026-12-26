using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Nexus.Api.Extensions;

/// <summary>
/// Limits password attempts per network address. Guessing one account from many addresses is stopped by
/// the account lockout instead. Counters are per instance, so N instances allow N times as many.
/// </summary>
internal static class RateLimiting
{
    public const string CredentialsPolicy = "credentials";

    // An office shares one address, so this has to leave room for a whole team signing in at nine o'clock.
    private const int DefaultAttemptsPerMinute = 30;

    public static void AddCredentialRateLimit(this IServiceCollection services, IConfiguration configuration)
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
