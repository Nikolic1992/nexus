using Nexus.Domain.Common;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities;

/// <summary>
/// Something that rules or escalations still have to look at. Saved in the transaction of its cause, and
/// deleted in the transaction of its effect, so the effect happens exactly once (ADR 0009).
/// </summary>
public sealed class AutomationEvent : Entity
{
    public const int MaxAttempts = 8;

    private AutomationEvent() { }

    public Guid TicketId { get; private set; }

    public AutomationEventKind Kind { get; private set; }

    /// <summary>The target in question, for events about one.</summary>
    public SlaKind? Target { get; private set; }

    /// <summary>The ticket before the change. Null for a new ticket.</summary>
    public RuleFacts? Before { get; private set; }

    public RuleFacts? After { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>Set after the last attempt. The row then stays for inspection.</summary>
    public DateTimeOffset? FailedAt { get; private set; }

    public static AutomationEvent TicketChanged(Guid ticketId, RuleFacts? before, RuleFacts after, DateTimeOffset now) => new()
    {
        TicketId = ticketId,
        Kind = AutomationEventKind.TicketChanged,
        Before = before,
        After = after,
        OccurredAt = now,
        NextAttemptAt = now,
    };

    public static AutomationEvent ForTarget(SlaTracking tracking, EscalationTrigger trigger, DateTimeOffset now) => new()
    {
        TicketId = tracking.TicketId,
        Kind = trigger == EscalationTrigger.Breached ? AutomationEventKind.SlaBreached : AutomationEventKind.SlaApproaching,
        Target = tracking.Kind,
        OccurredAt = now,
        NextAttemptAt = now,
    };

    /// <summary>Returns true when that was the last attempt.</summary>
    public bool Postpone(DateTimeOffset now)
    {
        Attempts++;
        NextAttemptAt = now + TimeSpan.FromSeconds(Math.Pow(2, Attempts));
        FailedAt = Attempts >= MaxAttempts ? now : null;
        return FailedAt is not null;
    }
}
