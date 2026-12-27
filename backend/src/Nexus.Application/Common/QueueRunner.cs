using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Common;

/// <summary>
/// Works through one queue. Claiming a piece of work, doing it and settling it are one transaction, so it is
/// done completely or not at all, by one instance. A claim is the row lock of that transaction: when an
/// instance dies, PostgreSQL releases it (ADR 0009).
/// </summary>
public abstract partial class QueueRunner<TWork>(
    IApplicationDbContext db, IQueueSql queue, TimeProvider timeProvider, ILogger logger)
    where TWork : QueuedWork
{
    private static readonly string QueueName = typeof(TWork).Name;

    /// <summary>Returns false when nothing is waiting.</summary>
    public async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        Guid? claimed = null;
        var occurredAt = default(DateTimeOffset);
        Activity? activity = null;

        try
        {
            var isDone = await db.ExecuteInTransactionAsync(
                async ct =>
                {
                    var now = timeProvider.GetUtcNow();

                    if (await queue.ClaimAsync<TWork>(now, ct) is not { } work)
                    {
                        return false;
                    }

                    (claimed, occurredAt) = (work.Id, work.OccurredAt);
                    // Only now: looking and finding nothing, every few seconds, is not worth a trace.
                    activity ??= NexusTelemetry.Source.StartActivity($"{QueueName} process", ActivityKind.Consumer);
                    activity?.SetTag("nexus.work.id", work.Id);
                    await HandleAsync(work, now, ct);
                    await db.SaveChangesAsync(ct);
                    return true;
                },
                cancellationToken);

            if (isDone)
            {
                NexusTelemetry.WorkDone(QueueName, timeProvider.GetUtcNow() - occurredAt);
            }

            return isDone;
        }
        catch (Exception exception) when (claimed is not null && !cancellationToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            await PostponeAsync(claimed.Value, exception, cancellationToken);
            return true;
        }
        finally
        {
            activity?.Dispose();
        }
    }

    /// <summary>Does the work and settles it, by deleting or marking the row. The caller saves.</summary>
    protected abstract Task HandleAsync(TWork work, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Says so where people look, when the last attempt has failed. The caller saves.</summary>
    protected virtual void OnGivenUp(TWork work, DateTimeOffset now)
    {
    }

    private async Task PostponeAsync(Guid id, Exception exception, CancellationToken cancellationToken)
    {
        var isLast = await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var now = timeProvider.GetUtcNow();

                // Gone or put aside: another instance was faster.
                if (await queue.LockAsync<TWork>(id, ct) is not { FailedAt: null } work)
                {
                    return false;
                }

                var isLast = work.Postpone(exception.GetType().Name, now);

                if (isLast)
                {
                    OnGivenUp(work, now);
                }

                await db.SaveChangesAsync(ct);
                return isLast;
            },
            cancellationToken);
        NexusTelemetry.WorkFailed(QueueName, isLast);

        if (isLast)
        {
            LogGivenUp(logger, exception, QueueName, id);
        }
        else if (exception is DbUpdateConcurrencyException)
        {
            LogConflict(logger, QueueName, id);
        }
        else
        {
            LogPostponed(logger, exception, QueueName, id);
        }
    }

    [LoggerMessage(LogLevel.Error, "{Queue} {WorkId} failed for the last time and was put aside")]
    private static partial void LogGivenUp(ILogger logger, Exception exception, string queue, Guid workId);

    [LoggerMessage(LogLevel.Warning, "{Queue} {WorkId} failed and will be tried again")]
    private static partial void LogPostponed(ILogger logger, Exception exception, string queue, Guid workId);

    [LoggerMessage(LogLevel.Information, "{Queue} {WorkId} met a change by somebody else and will be tried again")]
    private static partial void LogConflict(ILogger logger, string queue, Guid workId);
}
