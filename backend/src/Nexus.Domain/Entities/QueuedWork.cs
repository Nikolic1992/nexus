using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>
/// Something that a background job still has to do. Saved in the transaction of its cause, so it can be
/// neither lost nor invented (ADR 0006, ADR 0009).
/// </summary>
public abstract class QueuedWork : Entity
{
    public const int MaxAttempts = 8;
    public const int LastErrorMaxLength = 200;

    public DateTimeOffset OccurredAt { get; protected init; }

    /// <summary>How often it has failed since it was queued, or since an administrator had it tried again.</summary>
    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; protected set; }

    /// <summary>Set after the last attempt. Nothing touches the row again until somebody asks for it.</summary>
    public DateTimeOffset? FailedAt { get; private set; }

    /// <summary>The kind of the last failure. The message, which can hold what people wrote, is in no table.</summary>
    public string? LastError { get; private set; }

    /// <summary>The wait after the first failure. Each further one doubles it.</summary>
    protected abstract TimeSpan FirstWait { get; }

    /// <summary>Returns true when that was the last attempt.</summary>
    public bool Postpone(string error, DateTimeOffset now)
    {
        LastError = error.Length <= LastErrorMaxLength ? error : error[..LastErrorMaxLength];
        NextAttemptAt = now + (FirstWait * Math.Pow(2, Attempts));
        Attempts++;
        FailedAt = Attempts >= MaxAttempts ? now : null;
        return FailedAt is not null;
    }

    /// <summary>Gives work that was put aside all of its attempts back. The last error stays until it succeeds.</summary>
    public void TryAgain(DateTimeOffset now)
    {
        Attempts = 0;
        NextAttemptAt = now;
        FailedAt = null;
    }
}
