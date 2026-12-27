using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;

namespace Nexus.Infrastructure.Messaging;

internal sealed class QueueSql(NexusDbContext db) : IQueueSql
{
    public async Task<TWork?> ClaimAsync<TWork>(DateTimeOffset now, CancellationToken cancellationToken)
        where TWork : QueuedWork
    {
        await db.Database.LimitIdleTimeAsync(cancellationToken);

        // Written out for each queue: the conditions have to be those of its partial index.
        FormattableString sql = typeof(TWork) == typeof(OutboxMessage)
            ? (FormattableString)$"""
                SELECT * FROM nexus.outbox_messages
                WHERE processed_at IS NULL AND failed_at IS NULL AND next_attempt_at <= {now}
                ORDER BY next_attempt_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
                """
            : $"""
                SELECT * FROM nexus.automation_events
                WHERE failed_at IS NULL AND next_attempt_at <= {now}
                ORDER BY next_attempt_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
                """;
        return await ReadAsync<TWork>(sql, cancellationToken);
    }

    public Task<TWork?> LockAsync<TWork>(Guid id, CancellationToken cancellationToken)
        where TWork : QueuedWork
    {
        FormattableString sql = typeof(TWork) == typeof(OutboxMessage)
            ? (FormattableString)$"SELECT * FROM nexus.outbox_messages WHERE id = {id} AND processed_at IS NULL FOR UPDATE"
            : $"SELECT * FROM nexus.automation_events WHERE id = {id} FOR UPDATE";
        return ReadAsync<TWork>(sql, cancellationToken);
    }

    /// <summary>A broken payload is one of the reasons to be in this list, so nothing here relies on it.</summary>
    public IQueryable<FailedWorkRow> Failed() => db.Database.SqlQuery<FailedWorkRow>(
        $"""
        SELECT id, 'AutomationEvent' AS queue, kind AS type, ticket_id, last_error, occurred_at, failed_at
        FROM nexus.automation_events WHERE failed_at IS NOT NULL
        UNION ALL
        SELECT id, 'OutboxMessage', type,
            CASE WHEN pg_input_is_valid(payload ->> 'ticketId', 'uuid') THEN (payload ->> 'ticketId')::uuid END,
            last_error, occurred_at, failed_at
        FROM nexus.outbox_messages WHERE failed_at IS NOT NULL
        """);

    private async Task<TWork?> ReadAsync<TWork>(FormattableString sql, CancellationToken cancellationToken)
        where TWork : QueuedWork =>
        // ToList, because composing further would wrap the statement in a subquery.
        (await db.Set<TWork>().FromSql(sql).ToListAsync(cancellationToken)).SingleOrDefault();
}

internal static class ClaimExtensions
{
    /// <summary>
    /// A machine that vanishes without closing its connection would keep its claim until the network gives
    /// up. This ends such a transaction after a minute.
    /// </summary>
    public static Task<int> LimitIdleTimeAsync(this DatabaseFacade database, CancellationToken cancellationToken) =>
        database.ExecuteSqlAsync($"SET LOCAL idle_in_transaction_session_timeout = '60s'", cancellationToken);
}
