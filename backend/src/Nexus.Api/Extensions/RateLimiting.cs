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

    /// <summary>
    /// Bulk changes that one person runs at the same time. Each saves up to 500 tickets one after the other.
    /// </summary>
    public const string BulkPolicy = "bulk";

    /// <summary>
    /// New tickets and replies. Everybody can register, and each of these is stored for good and tells other
    /// people about itself. Nobody types this fast; a script does.
    /// </summary>
    public const string SubmissionsPolicy = "submissions";

    /// <summary>Uploads of up to 10 MB each, which would otherwise fill the disk.</summary>
    public const string UploadsPolicy = "uploads";

    private const int ExportsAtOnce = 2;
    private const int BulkChangesAtOnce = 2;
    private const int DefaultSubmissionsPerMinute = 60;
    private const int DefaultUploadsPerMinute = 30;

    // An office shares one address, so this has to leave room for a whole team signing in at nine o'clock.
    private const int DefaultAttemptsPerMinute = 30;

    public static void AddRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var attempts = configuration.GetValue("RateLimiting:CredentialAttemptsPerMinute", DefaultAttemptsPerMinute);
        var submissions = configuration.GetValue("RateLimiting:SubmissionsPerMinute", DefaultSubmissionsPerMinute);
        var uploads = configuration.GetValue("RateLimiting:UploadsPerMinute", DefaultUploadsPerMinute);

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

            options.AddPolicy(CredentialsPolicy, context => PerMinute(PartitionKey(context.Connection.RemoteIpAddress), attempts));
            options.AddPolicy(SubmissionsPolicy, context => PerMinute(Person(context), submissions));
            options.AddPolicy(UploadsPolicy, context => PerMinute(Person(context), uploads));
            options.AddPolicy(ExportsPolicy, context => AtOnce(Person(context), ExportsAtOnce));
            options.AddPolicy(BulkPolicy, context => AtOnce(Person(context), BulkChangesAtOnce));
        });
    }

    private static RateLimitPartition<string> PerMinute(string key, int limit) => RateLimitPartition.GetFixedWindowLimiter(
        key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });

    private static RateLimitPartition<string> AtOnce(string key, int limit) => RateLimitPartition.GetConcurrencyLimiter(
        key, _ => new ConcurrencyLimiterOptions { PermitLimit = limit });

    /// <summary>Known already, because authentication comes before the limits.</summary>
    private static string Person(HttpContext context) => context.User.FindFirstValue(NexusClaims.Subject) ?? "";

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
