using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Interfaces;
using Npgsql;

namespace Nexus.Infrastructure.Persistence;

internal sealed class AdministrationSql(NexusDbContext db) : IAdministrationSql
{
    /// <summary>Any number will do, as long as nothing else in this database uses it.</summary>
    private const long AdministrationLock = 8_001;

    public async Task LockAdministrationAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.Database.ExecuteSqlAsync(
                $"""
                WITH usual AS MATERIALIZED (SELECT current_setting('lock_timeout') AS timeout)
                SELECT set_config('lock_timeout', '20s', true),
                    pg_advisory_xact_lock({AdministrationLock}),
                    set_config('lock_timeout', usual.timeout, true)
                FROM usual
                """,
                cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            // Translated here, because the retry policy would otherwise wait for the same lock again.
            throw new BusyException("Another administrator is changing something large at this moment.");
        }
    }

    public Task HoldPlacementAsync(
        Guid departmentId, Guid? teamId, Guid? assigneeId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM nexus.departments WHERE id = {departmentId} FOR KEY SHARE;
            SELECT 1 FROM nexus.teams WHERE id = {teamId} FOR KEY SHARE;
            SELECT 1 FROM nexus.users WHERE id = {assigneeId} FOR KEY SHARE
            """,
            cancellationToken);

    // FOR UPDATE and nothing weaker: it is the only lock that waits for FOR KEY SHARE.
    public Task LockDepartmentAsync(Guid departmentId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM nexus.departments WHERE id = {departmentId} FOR UPDATE", cancellationToken);

    public Task LockTeamAsync(Guid teamId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM nexus.teams WHERE id = {teamId} FOR UPDATE", cancellationToken);

    public Task LockUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM nexus.users WHERE id = ANY ({userIds.ToArray()}) ORDER BY id FOR UPDATE", cancellationToken);

    public Task LockTicketsAsync(IReadOnlyCollection<Guid> ticketIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM nexus.tickets WHERE id = ANY ({ticketIds.ToArray()}) ORDER BY id FOR UPDATE", cancellationToken);

    public Task<int> CountSavedViewsAsync(
        Guid organizationId, SavedViewField field, Guid value, CancellationToken cancellationToken)
    {
        var name = JsonNamingPolicy.CamelCase.ConvertName(field.ToString());
        var text = value.ToString();

        return db.Database
            .SqlQuery<int>(
                $"""
                SELECT count(*)::int AS "Value" FROM nexus.saved_views v
                JOIN nexus.users u ON u.id = v.user_id
                WHERE u.organization_id = {organizationId} AND v.filter @> jsonb_build_object({name}, jsonb_build_array({text}))
                """)
            .SingleAsync(cancellationToken);
    }
}
