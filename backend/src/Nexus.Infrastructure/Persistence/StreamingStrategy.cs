using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace Nexus.Infrastructure.Persistence;

/// <summary>
/// Starts queries whose result is not held in memory. EF Core reads a complete result first whenever the
/// current execution strategy could repeat the query, and decides that while it prepares the query. So
/// this strategy, which never repeats anything, is the current one for that moment only.
/// </summary>
internal sealed class StreamingStrategy(DbContext context) : NpgsqlRetryingExecutionStrategy(context, maxRetryCount: 0)
{
    public IAsyncEnumerator<T> Start<T>(IQueryable<T> query, CancellationToken cancellationToken)
    {
        var outer = Current;
        Current = this;

        try
        {
            return query.AsAsyncEnumerable().GetAsyncEnumerator(cancellationToken);
        }
        finally
        {
            Current = outer;
        }
    }
}
