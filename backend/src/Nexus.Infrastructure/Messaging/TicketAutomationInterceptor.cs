using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Infrastructure.Messaging;

/// <summary>
/// Hands a ticket to the workflow rules when a person opens it or changes something that rules look at, in
/// the same save. What the automation changes is left out, which is why rules cannot start each other.
/// </summary>
internal sealed class TicketAutomationInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Enqueue(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Enqueue(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Enqueue(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Entries() has looked for changes, so the states below are up to date.
        foreach (var entry in context.ChangeTracker.Entries<Ticket>().ToList())
        {
            var ticket = entry.Entity;

            if (entry.State is not (EntityState.Added or EntityState.Modified)
                || ticket.DeletedAt is not null
                || !ticket.History.Any(h => h.ActorId is not null && context.Entry(h).State == EntityState.Added))
            {
                continue;
            }

            var before = entry.State == EntityState.Added ? null : FactsOf(entry.OriginalValues);
            var after = FactsOf(entry.CurrentValues);

            if (before != after)
            {
                context.Set<AutomationEvent>().Add(
                    AutomationEvent.TicketChanged(ticket.Id, before, after, ticket.History.Max(h => h.OccurredAt)));
            }
        }
    }

    private static RuleFacts FactsOf(PropertyValues values) => new(
        values.GetValue<Guid>(nameof(Ticket.DepartmentId)),
        values.GetValue<Guid?>(nameof(Ticket.CategoryId)),
        values.GetValue<TicketPriority>(nameof(Ticket.Priority)));
}
