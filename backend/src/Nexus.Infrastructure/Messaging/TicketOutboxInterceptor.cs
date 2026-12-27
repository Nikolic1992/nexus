using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexus.Domain.Entities;

namespace Nexus.Infrastructure.Messaging;

/// <summary>What a ticket event carries. Consumers read the history entry itself, with its access rules.</summary>
/// <param name="ActorId">Null when NEXUS did it by itself.</param>
public sealed record TicketEvent(Guid TicketId, Guid HistoryId, Guid? ActorId, bool IsInternal);

/// <summary>
/// Adds one outbox message for every new history entry, in the same save. No use case can forget to
/// publish its event, and an event cannot exist without the change it announces.
/// </summary>
internal sealed class TicketOutboxInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Publish(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Publish(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Publish(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var added = context.ChangeTracker.Entries<TicketHistoryEntry>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        foreach (var entry in added)
        {
            var payload = new TicketEvent(entry.TicketId, entry.Id, entry.ActorId, entry.IsInternal);
            context.Set<OutboxMessage>().Add(OutboxMessage.Create(
                $"ticket.{JsonNamingPolicy.SnakeCaseLower.ConvertName(entry.Action.ToString())}",
                JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
                entry.OccurredAt));
        }
    }
}
