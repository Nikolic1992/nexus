using System.ComponentModel.DataAnnotations;

namespace Nexus.Infrastructure.Identity;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>HMAC-SHA256 gains nothing from longer keys and is weakened by shorter ones.</summary>
    public const int SigningKeyMinBytes = 32;

    [Required]
    public string Issuer { get; init; } = "nexus-api";

    [Required]
    public string Audience { get; init; } = "nexus-web";

    /// <summary>Base64. A secret: comes from user secrets or the environment, never from appsettings.json.</summary>
    public string SigningKey { get; init; } = "";

    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>A session unused for this long ends.</summary>
    public TimeSpan SessionIdleLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>A session this old ends even when it is used daily.</summary>
    public TimeSpan SessionAbsoluteLifetime { get; init; } = TimeSpan.FromDays(30);

    /// <summary>How long a used refresh token may be repeated by a browser that lost the response.</summary>
    public TimeSpan LostResponseGrace { get; init; } = TimeSpan.FromSeconds(10);

    public byte[] SigningKeyBytes => Convert.FromBase64String(SigningKey);

    public bool HasUsableSigningKey()
    {
        var buffer = new byte[SigningKey.Length];
        return Convert.TryFromBase64String(SigningKey, buffer, out var length) && length >= SigningKeyMinBytes;
    }
}
