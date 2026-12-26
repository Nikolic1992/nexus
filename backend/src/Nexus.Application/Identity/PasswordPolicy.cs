namespace Nexus.Application.Identity;

/// <summary>
/// Length is what makes a password hard to guess. Rules such as "one symbol" mostly produce
/// "Password1!", so there are none, following NIST SP 800-63B.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 12;

    /// <summary>Generous for passphrases, and stops oversized input from reaching the password hash.</summary>
    public const int MaxLength = 128;
}
