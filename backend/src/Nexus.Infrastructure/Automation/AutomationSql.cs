using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;

namespace Nexus.Infrastructure.Automation;

internal sealed class AutomationSql(NexusDbContext db) : IAutomationSql
{
    /// <summary>Any number will do, as long as nothing else in this database uses it.</summary>
    private const long RulesLock = 6_001;

    public async Task LockRulesAsync(bool exclusive, CancellationToken cancellationToken)
    {
        if (exclusive)
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({RulesLock})", cancellationToken);
        }
        else
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared({RulesLock})", cancellationToken);
        }
    }

    public Task<List<SlaTracking>> LockTrackingAsync(Guid ticketId, CancellationToken cancellationToken) =>
        db.SlaTracking
            .FromSql($"SELECT * FROM nexus.sla_tracking WHERE ticket_id = {ticketId} ORDER BY kind FOR UPDATE")
            .ToListAsync(cancellationToken);

    public async Task<List<SlaTracking>> ClaimDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        await LimitIdleTimeAsync(cancellationToken);

        return await db.SlaTracking
            .FromSql(
                $"""
                SELECT * FROM nexus.sla_tracking
                WHERE completed_at IS NULL AND breached_at IS NULL
                    AND (due_at <= {now} OR (warned_at IS NULL AND warn_at <= {now}))
                ORDER BY due_at, ticket_id, kind
                LIMIT {limit}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
    }

    public async Task<AutomationEvent?> ClaimEventAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await LimitIdleTimeAsync(cancellationToken);

        var events = await db.AutomationEvents
            .FromSql(
                $"""
                SELECT * FROM nexus.automation_events
                WHERE failed_at IS NULL AND next_attempt_at <= {now}
                ORDER BY next_attempt_at, id
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        return events.SingleOrDefault();
    }

    public async Task<AutomationEvent?> LockEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        (await db.AutomationEvents
            .FromSql($"SELECT * FROM nexus.automation_events WHERE id = {eventId} FOR UPDATE")
            .ToListAsync(cancellationToken))
        .SingleOrDefault();

    /// <summary>
    /// A machine that vanishes without closing its connection would keep its claim until the network gives
    /// up. This ends such a transaction after a minute.
    /// </summary>
    private Task<int> LimitIdleTimeAsync(CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SET LOCAL idle_in_transaction_session_timeout = '60s'", cancellationToken);
}
