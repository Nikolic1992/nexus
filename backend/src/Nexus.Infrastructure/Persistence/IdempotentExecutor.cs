using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Interfaces;
using Npgsql;

namespace Nexus.Infrastructure.Persistence;

internal sealed partial class IdempotentExecutor(NexusDbContext db, TimeProvider timeProvider) : IIdempotentExecutor
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<T> ExecuteAsync<T>(
        IdempotentRequest request, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        if (request.Key is not { } key)
        {
            return await db.ExecuteInTransactionAsync(operation, cancellationToken);
        }

        if (!WellFormedKey().IsMatch(key))
        {
            throw new RequestValidationException(
                "idempotencyKey", "The Idempotency-Key header must be 8 to 64 letters, digits, dashes or underscores.");
        }

        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { request.Operation, request.Body }, Json));

        return await db.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!await TryClaimAsync(request.UserId, key, hash, ct))
                {
                    return await ReplayAsync<T>(request.UserId, key, hash, ct);
                }

                var response = await operation(ct);
                var body = JsonSerializer.Serialize(response, Json);
                await db.IdempotencyRecords
                    .Where(r => r.UserId == request.UserId && r.Key == key)
                    .ExecuteUpdateAsync(update => update.SetProperty(r => r.ResponseBody, body), ct);
                return response;
            },
            cancellationToken);
    }

    /// <summary>
    /// Inserts the record, or returns false when it exists. If another request holds the key at this
    /// moment, the insert waits until that request has committed or rolled back.
    /// </summary>
    private async Task<bool> TryClaimAsync(Guid userId, string key, byte[] hash, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var expiresAt = now + Lifetime;

        try
        {
            // Applies to this transaction only. A waiting request occupies a database connection.
            await db.Database.ExecuteSqlAsync($"SET LOCAL lock_timeout = '5s'", cancellationToken);
            await db.IdempotencyRecords
                .Where(r => r.UserId == userId && r.ExpiresAt <= now)
                .ExecuteDeleteAsync(cancellationToken);

            var inserted = await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.idempotency_records (user_id, key, request_hash, response_body, created_at, expires_at)
                VALUES ({userId}, {key}, {hash}, 'null'::jsonb, {now}, {expiresAt})
                ON CONFLICT (user_id, key) DO NOTHING
                """,
                cancellationToken);

            return inserted == 1;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            // Translated here, because the retry policy would otherwise wait for the same lock again.
            throw new IdempotencyException(
                "idempotency.in_progress", "The first request with this key is still running. Try again in a moment.", isInProgress: true);
        }
    }

    private async Task<T> ReplayAsync<T>(Guid userId, string key, byte[] hash, CancellationToken cancellationToken)
    {
        var record = await db.IdempotencyRecords
            .AsNoTracking()
            .SingleAsync(r => r.UserId == userId && r.Key == key, cancellationToken);

        return record.RequestHash.AsSpan().SequenceEqual(hash)
            ? JsonSerializer.Deserialize<T>(record.ResponseBody, Json)!
            : throw new IdempotencyException(
                "idempotency.key_reused", "This Idempotency-Key was already used for a different request.");
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{8,64}\z")]
    private static partial Regex WellFormedKey();
}
