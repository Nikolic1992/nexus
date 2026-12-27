using Nexus.Application.Features.Sla;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Automation;

/// <summary>
/// Notices deadlines that are close or have passed. Marks each once, records it in the ticket's history,
/// which also announces it in the outbox, and leaves an event for the escalations.
/// </summary>
/// <remarks>
/// All of that is one transaction on rows that no other instance holds. If it does not commit, nothing has
/// happened, and the next pass finds the same rows again. The ticket itself is not touched, so nobody who
/// is editing it is disturbed.
/// </remarks>
public sealed class SlaMonitor(IApplicationDbContext db, IAutomationSql sql, TimeProvider timeProvider)
{
    private const int BatchSize = 50;

    /// <summary>Returns true when there may be more to do.</summary>
    public Task<bool> RunAsync(CancellationToken cancellationToken) =>
        db.ExecuteInTransactionAsync(
            async ct =>
            {
                await sql.LockRulesAsync(exclusive: false, ct);
                var now = timeProvider.GetUtcNow();
                var due = await sql.ClaimDueAsync(now, BatchSize, ct);

                foreach (var target in due)
                {
                    if (target.BreachIfDue(now))
                    {
                        db.TicketHistory.Add(SlaTracker.BreachEntry(target, now));
                        db.AutomationEvents.Add(AutomationEvent.ForTarget(target, EscalationTrigger.Breached, now));
                    }
                    else if (target.WarnIfClose(now))
                    {
                        db.TicketHistory.Add(SlaTracker.WarningEntry(target, now));
                        db.AutomationEvents.Add(AutomationEvent.ForTarget(target, EscalationTrigger.Approaching, now));
                    }
                }

                await db.SaveChangesAsync(ct);
                return due.Count == BatchSize;
            },
            cancellationToken);
}
