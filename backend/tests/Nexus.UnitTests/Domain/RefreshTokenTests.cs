using Nexus.Domain.Entities;

namespace Nexus.UnitTests.Domain;

public sealed class RefreshTokenTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Idle = TimeSpan.FromDays(7);
    private static readonly TimeSpan Absolute = TimeSpan.FromDays(30);
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);

    private readonly RefreshToken token = RefreshToken.StartFamily(Guid.NewGuid(), [1], Start, Idle, Absolute);

    [Fact]
    public void Rotation_uses_the_token_up_and_stays_in_the_family()
    {
        var next = token.Rotate([2], Start.AddHours(1), Idle);

        Assert.False(token.IsUsable(Start.AddHours(1)));
        Assert.True(next.IsUsable(Start.AddHours(1)));
        Assert.Equal(token.FamilyId, next.FamilyId);
        Assert.Equal(next.Id, token.ReplacedById);
        Assert.Equal(Start.AddHours(1) + Idle, next.ExpiresAt);
    }

    [Fact]
    public void Rotation_never_extends_a_session_past_its_absolute_end()
    {
        var next = token.Rotate([2], Start.AddDays(28), Idle);

        Assert.Equal(Start + Absolute, next.ExpiresAt);
        Assert.False(next.IsUsable(Start + Absolute));
    }

    [Fact]
    public void Repeated_replays_do_not_extend_the_grace_period()
    {
        token.Rotate([2], Start, Idle);
        var second = token.Rotate([3], Start.AddSeconds(9), Idle);

        Assert.True(token.IsLostResponse(second, Start.AddSeconds(10), Grace));
        Assert.False(token.IsLostResponse(second, Start.AddSeconds(11), Grace));
    }

    [Fact]
    public void A_used_or_missing_replacement_is_not_a_lost_response()
    {
        var next = token.Rotate([2], Start, Idle);
        next.Rotate([3], Start.AddSeconds(1), Idle);

        Assert.False(token.IsLostResponse(next, Start.AddSeconds(2), Grace));
        Assert.False(token.IsLostResponse(null, Start.AddSeconds(2), Grace));
    }
}
