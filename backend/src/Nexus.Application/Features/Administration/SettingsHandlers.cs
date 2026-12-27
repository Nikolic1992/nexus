using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Administration;

/// <param name="TimeZone">IANA identifier. Business hours, the days in filters and reports follow it.</param>
/// <param name="OpenTickets">Whose deadlines are worked out again when the time zone changes.</param>
public sealed record OrganizationSettings(string TimeZone, int OpenTickets, int Version, DateTimeOffset UpdatedAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SettingsRequest(string TimeZone, int Version);

internal sealed class SettingsRequestValidator : AbstractValidator<SettingsRequest>
{
    public SettingsRequestValidator() => RuleFor(r => r.TimeZone)
        .Cascade(CascadeMode.Stop)
        .Must(id => !string.IsNullOrWhiteSpace(id)).WithMessage("Choose a time zone.")
        .Must(id => id.Length <= Organization.TimeZoneIdMaxLength && Organization.IsKnownTimeZone(id))
        .WithMessage("Choose a time zone from the list.");
}

/// <summary>Only what the application really uses. Everything else is configuration of the installation.</summary>
public sealed class SettingsHandler(
    IApplicationDbContext db, AccessGuard guard, SlaTracker sla, AuditTrail audit, TimeProvider timeProvider)
{
    public async Task<OrganizationSettings> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.SettingsManage, cancellationToken);
        return await ReadAsync(caller, cancellationToken);
    }

    public Task<OrganizationSettings> ReplaceAsync(Guid userId, SettingsRequest request, CancellationToken cancellationToken) =>
        db.ExecuteInTransactionAsync(
            async ct =>
            {
                var caller = await guard.EnterAsync(userId, Permissions.SettingsManage, ct);
                await sla.ChangeRulesAsync(
                    caller.OrganizationId,
                    timeProvider.GetUtcNow(),
                    async () =>
                    {
                        var organization = await db.Organizations.SingleAsync(o => o.Id == caller.OrganizationId, ct);
                        VersionCheck.Ensure(organization.Version, request.Version);
                        var before = organization.TimeZoneId;
                        organization.ChangeTimeZone(request.TimeZone);

                        if (organization.TimeZoneId != before)
                        {
                            audit.Record(
                                caller.OrganizationId, userId, AuditActions.SettingsChanged,
                                new AuditSubject(AuditEntities.Settings, organization.Id, organization.Name),
                                [new AuditChange("timeZone", before, organization.TimeZoneId)]);
                        }

                        return true;
                    },
                    ct);
                return await ReadAsync(caller, ct);
            },
            cancellationToken);

    private Task<OrganizationSettings> ReadAsync(Administrator caller, CancellationToken cancellationToken) =>
        db.Organizations
            .Where(o => o.Id == caller.OrganizationId)
            .Select(o => new OrganizationSettings(
                o.TimeZoneId,
                db.Tickets.Unfinished().Count(t => t.OrganizationId == o.Id && t.DeletedAt == null),
                o.Version,
                o.UpdatedAt))
            .SingleAsync(cancellationToken);
}
