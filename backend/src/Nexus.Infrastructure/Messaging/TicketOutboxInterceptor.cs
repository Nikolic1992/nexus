using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexus.Application.Features.Messaging;
using Nexus.Domain.Entities;

namespace Nexus.Infrastructure.Messaging;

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
            context.Set<OutboxMessage>().Add(TicketEvent.MessageFor(entry));
        }
    }
}
