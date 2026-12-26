namespace Nexus.Application.Interfaces;

/// <param name="Key">From the Idempotency-Key header. Without one the operation simply runs.</param>
/// <param name="Operation">What the key was used for, including the record it applies to.</param>
/// <param name="Body">The request. A repeat has to match it.</param>
public sealed record IdempotentRequest(Guid UserId, string? Key, string Operation, object Body);

public interface IIdempotentExecutor
{
    /// <summary>
    /// Runs the operation in one transaction together with the record of its key. A repeat, even one that
    /// arrives at the same moment, receives the first result instead of running again (ADR 0006).
    /// </summary>
    Task<T> ExecuteAsync<T>(
        IdempotentRequest request, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);
}
