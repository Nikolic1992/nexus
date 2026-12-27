using System.Text.Json;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Messaging;

/// <summary>What the outbox says about a ticket. Consumers read the history entry itself, with its access rules.</summary>
/// <param name="ActorId">Null when NEXUS did it by itself.</param>
/// <param name="IsInternal">
/// Only for people who work in the ticket's department. A requester must never learn of such an event, not
/// even that there was one.
/// </param>
/// <param name="IsPast">
/// Set by the update to version 0.8 on everything that was still waiting then. Such events reach the audit
/// log, but nobody is notified about them.
/// </param>
public sealed record TicketEvent(Guid TicketId, Guid HistoryId, Guid? ActorId, bool IsInternal, bool IsPast = false)
{
    private const string Prefix = "ticket.";

    /// <summary>All message types about tickets, one for each action in the history.</summary>
    public static IReadOnlyList<string> Types { get; } = [.. Enum.GetValues<TicketAction>().Select(TypeOf)];

    public static bool IsTypeOf(string type) => type.StartsWith(Prefix, StringComparison.Ordinal);

    public static string TypeOf(TicketAction action) => Prefix + JsonNamingPolicy.SnakeCaseLower.ConvertName(action.ToString());

    public static OutboxMessage MessageFor(TicketHistoryEntry entry) => OutboxMessage.Create(
        TypeOf(entry.Action),
        JsonSerializer.Serialize(
            new TicketEvent(entry.TicketId, entry.Id, entry.ActorId, entry.IsInternal), JsonSerializerOptions.Web),
        entry.OccurredAt);

    public static TicketEvent Read(OutboxMessage message) =>
        JsonSerializer.Deserialize<TicketEvent>(message.Payload, JsonSerializerOptions.Web) is { } read && read.HistoryId != Guid.Empty
            ? read
            : throw new InvalidOperationException($"Message {message.Id} does not say which history entry it is about.");
}
