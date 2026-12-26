using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>An event waiting to be delivered, saved in the same transaction as its cause (ADR 0006).</summary>
public sealed class OutboxMessage : Entity
{
    public const int TypeMaxLength = 80;

    private OutboxMessage() { }

    public string Type { get; private set; } = null!;

    /// <summary>JSON holding identifiers only. Whoever handles the message reads the rest, with its access rules.</summary>
    public string Payload { get; private set; } = null!;

    public DateTimeOffset OccurredAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public DateTimeOffset? FailedAt { get; private set; }

    public static OutboxMessage Create(string type, string payload, DateTimeOffset occurredAt) =>
        new() { Type = type, Payload = payload, OccurredAt = occurredAt, NextAttemptAt = occurredAt };
}
