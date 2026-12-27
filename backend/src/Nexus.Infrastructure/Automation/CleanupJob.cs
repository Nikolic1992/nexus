using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Application.Common;
using Nexus.Infrastructure.Persistence;

namespace Nexus.Infrastructure.Automation;

/// <summary>
/// Deletes old rows in small batches, each a transaction of its own. Locks are therefore short, and an
/// instance that dies loses nothing. Rows that another instance is deleting, or a request is using, are
/// passed over.
/// </summary>
public sealed partial class CleanupJob(
    NexusDbContext db, IOptions<CleanupOptions> options, TimeProvider timeProvider, ILogger<CleanupJob> logger)
{
    public const int BatchSize = 1_000;

    /// <summary>Does one batch for each table. Returns true when any of them may have more.</summary>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var delivered = now.AddDays(-options.Value.DeliveredMessageDays);
        var ran = now.AddDays(-options.Value.RuleRunDays);
        var told = now.AddDays(-options.Value.NotificationDays);

        // Messages that were given up stay until somebody has dealt with them.
        var hasMore = await DeleteAsync(
            "outbox_messages",
            $"""
            DELETE FROM nexus.outbox_messages WHERE ctid = ANY (ARRAY(
                SELECT ctid FROM nexus.outbox_messages WHERE processed_at < {delivered}
                LIMIT {BatchSize} FOR UPDATE SKIP LOCKED))
            """,
            cancellationToken);

        hasMore |= await DeleteAsync(
            "workflow_executions",
            $"""
            DELETE FROM nexus.workflow_executions WHERE ctid = ANY (ARRAY(
                SELECT old.ctid FROM nexus.workflow_executions old WHERE old.occurred_at < {ran}
                    AND EXISTS (SELECT 1 FROM nexus.workflow_executions newer
                        WHERE newer.rule_id = old.rule_id AND newer.occurred_at > old.occurred_at)
                LIMIT {BatchSize} FOR UPDATE SKIP LOCKED))
            """,
            cancellationToken);

        hasMore |= await DeleteAsync(
            "notifications",
            $"""
            DELETE FROM nexus.notifications WHERE ctid = ANY (ARRAY(
                SELECT ctid FROM nexus.notifications WHERE created_at < {told}
                LIMIT {BatchSize} FOR UPDATE SKIP LOCKED))
            """,
            cancellationToken);

        hasMore |= await DeleteAsync(
            "idempotency_records",
            $"""
            DELETE FROM nexus.idempotency_records WHERE ctid = ANY (ARRAY(
                SELECT ctid FROM nexus.idempotency_records WHERE expires_at <= {now}
                LIMIT {BatchSize} FOR UPDATE SKIP LOCKED))
            """,
            cancellationToken);

        // Until the session's absolute end, a used token is what a replay is recognised by (ADR 0004).
        hasMore |= await DeleteAsync(
            "refresh_tokens",
            $"""
            DELETE FROM nexus.refresh_tokens WHERE ctid = ANY (ARRAY(
                SELECT ctid FROM nexus.refresh_tokens WHERE family_expires_at <= {now}
                LIMIT {BatchSize} FOR UPDATE SKIP LOCKED))
            """,
            cancellationToken);

        return hasMore;
    }

    private async Task<bool> DeleteAsync(string table, FormattableString sql, CancellationToken cancellationToken)
    {
        var count = await db.Database.ExecuteSqlAsync(sql, cancellationToken);

        if (count > 0)
        {
            NexusTelemetry.RowsRemoved(table, count);
            LogRemoved(count, table);
        }

        return count == BatchSize;
    }

    [LoggerMessage(LogLevel.Information, "Removed {Count} old rows from {Table}")]
    private partial void LogRemoved(int count, string table);
}
