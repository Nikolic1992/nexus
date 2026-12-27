namespace Nexus.Application.Common;

/// <summary>
/// The record does not exist or the caller may not know that it does. Both look the same on purpose.
/// </summary>
public sealed class NotFoundException() : Exception("The record does not exist or is not visible to the caller.");

/// <summary>The caller may see the record but not do this to it. The message is shown to them.</summary>
public sealed class AccessDeniedException(string message) : Exception(message);

/// <summary>Something else has to finish first, and nothing was changed. The message is shown to the caller.</summary>
public sealed class BusyException(string message) : Exception(message);

/// <summary>An idempotency key was misused, or its first request is still running.</summary>
public sealed class IdempotencyException(string code, string message, bool isInProgress = false) : Exception(message)
{
    public string Code { get; } = code;

    public bool IsInProgress { get; } = isInProgress;
}
