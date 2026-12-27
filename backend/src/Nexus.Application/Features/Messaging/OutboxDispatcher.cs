using Microsoft.Extensions.Logging;
using Nexus.Application.Common;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Messaging;

/// <summary>
/// Delivers the messages of the outbox to their consumers (ADR 0006). Messages come roughly in the order of
/// their events, but one that failed is overtaken by those after it.
/// </summary>
public sealed class OutboxDispatcher(
    IApplicationDbContext db,
    IQueueSql queue,
    IEnumerable<IOutboxConsumer> consumers,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcher> logger) : QueueRunner<OutboxMessage>(db, queue, timeProvider, logger)
{
    protected override async Task HandleAsync(OutboxMessage work, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var interested = consumers.Where(c => c.WantsToHear(work.Type)).ToList();

        // Never "delivered" to nobody. An instance of the next version may know what to do with it, and
        // otherwise it ends up in the list of failures, where somebody can see it.
        if (interested.Count == 0)
        {
            throw new NoConsumerException(work.Type);
        }

        foreach (var consumer in interested)
        {
            await consumer.HandleAsync(work, cancellationToken);
        }

        work.MarkDelivered(now);
    }
}

public sealed class NoConsumerException(string type) : Exception($"Nothing here handles messages of the type \"{type}\".");
