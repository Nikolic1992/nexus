using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Messaging;
using Nexus.Infrastructure.Persistence;
using Npgsql;

namespace Nexus.Infrastructure.Automation;

internal sealed class AutomationSql(NexusDbContext db) : IAutomationSql
{
    /// <summary>Any number will do, as long as nothing else in this database uses it.</summary>
    private const long RulesLock = 6_001;

    /// <summary>In one statement. Large enough to be quick and small enough for the time limit of a command.</summary>
    private const int BatchSize = 5_000;

    public async Task LockRulesAsync(bool exclusive, CancellationToken cancellationToken)
    {
        try
        {
            // Longer than any other lock is waited for, because bringing many tickets in line with a new policy
            // takes seconds. The limit of the transaction applies again afterwards.
            await db.Database.ExecuteSqlAsync(
                $"""
                WITH usual AS MATERIALIZED (SELECT current_setting('lock_timeout') AS timeout)
                SELECT set_config('lock_timeout', '20s', true),
                    CASE WHEN {exclusive} THEN pg_advisory_xact_lock({RulesLock}) ELSE pg_advisory_xact_lock_shared({RulesLock}) END,
                    set_config('lock_timeout', usual.timeout, true)
                FROM usual
                """,
                cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            // Translated here, because the retry policy would otherwise wait for the same lock again.
            throw new BusyException("The SLA policies are being changed at this moment, and every open ticket with them.");
        }
    }

    public Task<List<SlaTracking>> LockTrackingAsync(Guid ticketId, CancellationToken cancellationToken) =>
        db.SlaTracking
            .FromSql($"SELECT * FROM nexus.sla_tracking WHERE ticket_id = {ticketId} ORDER BY kind FOR UPDATE")
            .ToListAsync(cancellationToken);

    public async Task<List<SlaTracking>> ClaimDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        await db.Database.LimitIdleTimeAsync(cancellationToken);

        // Two statements, because each then reads the first rows of its own index. With one condition for both,
        // PostgreSQL goes through the whole table, every few seconds.
        var due = await db.SlaTracking
            .FromSql(
                $"""
                SELECT * FROM nexus.sla_tracking
                WHERE completed_at IS NULL AND breached_at IS NULL AND due_at <= {now}
                ORDER BY due_at LIMIT {limit} FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        var close = await db.SlaTracking
            .FromSql(
                $"""
                SELECT * FROM nexus.sla_tracking
                WHERE completed_at IS NULL AND breached_at IS NULL AND warned_at IS NULL AND warn_at <= {now} AND due_at > {now}
                ORDER BY warn_at LIMIT {limit - due.Count} FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        return [.. due, .. close];
    }

    public async Task SaveTrackingAsync(IReadOnlyCollection<SlaTracking> targets, CancellationToken cancellationToken)
    {
        foreach (var batch in targets.Chunk(BatchSize))
        {
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.sla_tracking (ticket_id, kind, business_hours_id, target, warning_percent, consumed,
                    running_since, paused_at, warn_at, due_at, warned_at, breached_at, completed_at)
                SELECT * FROM unnest(
                    {Array.ConvertAll(batch, t => t.TicketId)},
                    {Array.ConvertAll(batch, t => t.Kind.ToString())},
                    {Array.ConvertAll(batch, t => t.BusinessHoursId)},
                    {Array.ConvertAll(batch, t => t.Target)},
                    {Array.ConvertAll(batch, t => t.WarningPercent)},
                    {Array.ConvertAll(batch, t => t.Consumed)},
                    {Array.ConvertAll(batch, t => t.RunningSince)},
                    {Array.ConvertAll(batch, t => t.PausedAt)},
                    {Array.ConvertAll(batch, t => t.WarnAt)},
                    {Array.ConvertAll(batch, t => t.DueAt)},
                    {Array.ConvertAll(batch, t => t.WarnedAt)},
                    {Array.ConvertAll(batch, t => t.BreachedAt)},
                    {Array.ConvertAll(batch, t => t.CompletedAt)})
                ON CONFLICT (ticket_id, kind) DO UPDATE SET
                    business_hours_id = excluded.business_hours_id,
                    target = excluded.target,
                    warning_percent = excluded.warning_percent,
                    consumed = excluded.consumed,
                    running_since = excluded.running_since,
                    paused_at = excluded.paused_at,
                    warn_at = excluded.warn_at,
                    due_at = excluded.due_at,
                    warned_at = excluded.warned_at,
                    breached_at = excluded.breached_at,
                    completed_at = excluded.completed_at
                """,
                cancellationToken);
        }
    }

    public async Task DeleteTrackingAsync(IReadOnlyCollection<SlaTracking> targets, CancellationToken cancellationToken)
    {
        foreach (var batch in targets.Chunk(BatchSize))
        {
            await db.Database.ExecuteSqlAsync(
                $"""
                DELETE FROM nexus.sla_tracking s
                USING unnest({Array.ConvertAll(batch, t => t.TicketId)}, {Array.ConvertAll(batch, t => t.Kind.ToString())}) gone(ticket_id, kind)
                WHERE s.ticket_id = gone.ticket_id AND s.kind = gone.kind
                """,
                cancellationToken);
        }
    }
}
