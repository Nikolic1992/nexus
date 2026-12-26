namespace Nexus.Domain.Exceptions;

/// <summary>
/// A business rule was violated. <see cref="Code"/> is a stable identifier that clients may branch on;
/// the message is safe to show to users.
/// </summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
