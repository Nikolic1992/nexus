using System.Net;
using Nexus.Api.Extensions;

namespace Nexus.UnitTests.Api;

public sealed class RateLimitingTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    [InlineData("203.0.113.7", "::ffff:203.0.113.7", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    public void Addresses_are_grouped_by_who_controls_them(string first, string second, bool shared) =>
        Assert.Equal(
            shared,
            RateLimiting.PartitionKey(IPAddress.Parse(first)) == RateLimiting.PartitionKey(IPAddress.Parse(second)));
}
