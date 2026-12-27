namespace Nexus.Domain.Entities;

/// <summary>An event waiting to be delivered, saved in the same transaction as its cause (ADR 0006).</summary>
public sealed class OutboxMessage : QueuedWork
{
    public const int TypeMaxLength = 80;

    private OutboxMessage() { }

    public string Type { get; private set; } = null!;

    /// <summary>JSON holding identifiers only. Whoever handles the message reads the rest, with its access rules.</summary>
    public string Payload { get; private set; } = null!;

    /// <summary>When every consumer had dealt with it.</summary>
    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <summary>All eight attempts take about twenty minutes, which outlasts the restart of whatever is down.</summary>
    protected override TimeSpan FirstWait => TimeSpan.FromSeconds(10);

    public static OutboxMessage Create(string type, string payload, DateTimeOffset occurredAt) =>
        new() { Type = type, Payload = payload, OccurredAt = occurredAt, NextAttemptAt = occurredAt };

    public void MarkDelivered(DateTimeOffset now) => ProcessedAt = now;
}
