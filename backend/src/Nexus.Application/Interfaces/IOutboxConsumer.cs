using Nexus.Domain.Entities;

namespace Nexus.Application.Interfaces;

/// <summary>
/// Somebody who has to hear about events. Runs in the transaction that marks the message as delivered, so
/// what a consumer writes through the context happens once, together with that mark.
/// </summary>
/// <remarks>
/// Delivery itself is at least once. Whatever a consumer does outside the database, such as sending an
/// email, can be repeated after a crash, and needs <see cref="Domain.Common.Entity.Id"/> of the message to
/// recognise it. When one consumer fails, the message is delivered to all of them again.
/// </remarks>
public interface IOutboxConsumer
{
    bool WantsToHear(string type);

    /// <summary>Adds what it has to say to the context. The dispatcher saves.</summary>
    Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);
}
