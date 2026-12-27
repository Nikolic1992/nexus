using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Interfaces;
using Nexus.Domain.Common;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Tickets;

/// <summary>Everything that matches the filters of the list, in its order.</summary>
public sealed record TicketExportQuery : TicketCriteria
{
    /// <summary>As for the list.</summary>
    public string? Sort { get; init; }
}

/// <summary>These tickets, in the order of the list: one page of it, or a selection.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportTicketsRequest
{
    public const int MaxTickets = 500;

    public IReadOnlyList<Guid> Ids { get; init => field = value ?? []; } = [];

    public string? Sort { get; init; }
}

/// <param name="WriteAsync">Writes the file while it is read from the database.</param>
public sealed record TicketExport(string FileName, Func<Stream, CancellationToken, Task> WriteAsync);

internal sealed class TicketExportQueryValidator : AbstractValidator<TicketExportQuery>
{
    public TicketExportQueryValidator()
    {
        Include(new TicketCriteriaValidator());
        RuleFor(q => q.Sort).TicketSort();
    }
}

internal sealed class ExportTicketsRequestValidator : AbstractValidator<ExportTicketsRequest>
{
    public ExportTicketsRequestValidator()
    {
        RuleFor(r => r.Ids)
            .Must(ids => ids.Count is > 0 and <= ExportTicketsRequest.MaxTickets)
            .WithMessage($"Send 1 to {ExportTicketsRequest.MaxTickets} tickets.");
        RuleFor(r => r.Sort).TicketSort();
    }
}

/// <summary>
/// The ticket list as a CSV file. Starts from the same query as the list, so it holds the same tickets,
/// and only what the list shows about them.
/// </summary>
public sealed class ExportTicketsHandler(
    IApplicationDbContext db, TicketFilter filter, TicketViewerReader viewers, TimeProvider timeProvider)
{
    private const int BufferSize = 32 * 1024;

    public async Task<TicketExport> MatchingAsync(Guid userId, TicketExportQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        return Export(viewer, filter.Apply(viewer, query), query.Sort, query.Search);
    }

    /// <summary>Tickets that the caller cannot see are left out without a word, like ones that do not exist.</summary>
    public async Task<TicketExport> SelectedAsync(Guid userId, ExportTicketsRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var tickets = db.Tickets.AsNoTracking().VisibleTo(viewer).Where(t => request.Ids.Contains(t.Id));
        return Export(viewer, tickets, request.Sort, search: null);
    }

    private TicketExport Export(TicketViewer viewer, IQueryable<Ticket> tickets, string? sort, string? search)
    {
        var rows = tickets.WithNames(db, viewer).InOrder(sort, search).Select(r => new Row(
            r.Ticket.Number,
            r.Ticket.Subject,
            r.Ticket.Status.ToString(),
            r.Ticket.Priority.ToString(),
            r.Department.Name,
            r.Team == null ? null : r.Team.Name,
            r.Requester.DisplayName,
            r.Assignee == null ? null : r.Assignee.DisplayName,
            r.Ticket.DueAt,
            r.Ticket.CreatedAt,
            r.Ticket.UpdatedAt,
            r.SlaDueAt));
        var day = viewer.TimeZone.ToLocalDate(timeProvider.GetUtcNow());

        return new TicketExport(
            string.Create(CultureInfo.InvariantCulture, $"nexus-tickets-{day:yyyy-MM-dd}.csv"),
            (output, ct) => WriteAsync(output, rows, viewer.TimeZone, ct));
    }

    private async Task WriteAsync(Stream output, IQueryable<Row> rows, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        // Not a StreamWriter: disposing one after a failure would still send its part of the file.
        var buffer = new ArrayBufferWriter<byte>(BufferSize);

        string? Time(DateTimeOffset? value) => value is { } instant
            ? zone.ToLocalTime(instant).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : null;

        // The byte order mark tells Excel that the file is UTF-8. Without it, "Štampač" arrives garbled.
        buffer.Write(Encoding.UTF8.Preamble);
        Encoding.UTF8.GetBytes(Csv.Line(
            "Number", "Subject", "Status", "Priority", "Department", "Team", "Requester", "Assignee",
            $"Due ({zone.Id})", $"Created ({zone.Id})", $"Updated ({zone.Id})", $"SLA deadline ({zone.Id})"), buffer);

        await foreach (var row in db.StreamAsync(rows, cancellationToken))
        {
            Encoding.UTF8.GetBytes(Csv.Line(
                TicketNumber.Format(row.Number), row.Subject, Words(row.Status), row.Priority, row.Department, row.Team,
                row.Requester, row.Assignee, Time(row.DueAt), Time(row.CreatedAt), Time(row.UpdatedAt),
                Time(row.SlaDueAt)), buffer);

            if (buffer.WrittenCount >= BufferSize)
            {
                // Waits whenever the reader is slower than the database, so nothing piles up in between.
                await output.WriteAsync(buffer.WrittenMemory, cancellationToken);
                buffer.ResetWrittenCount();
            }
        }

        await output.WriteAsync(buffer.WrittenMemory, cancellationToken);
    }

    /// <summary>"PendingCustomer" becomes "Pending customer".</summary>
    private static string Words(string status) => string.Concat(
        status.Select((c, i) => i > 0 && char.IsUpper(c) ? $" {char.ToLowerInvariant(c)}" : c.ToString()));

    private sealed record Row(
        long Number,
        string Subject,
        string Status,
        string Priority,
        string Department,
        string? Team,
        string Requester,
        string? Assignee,
        DateTimeOffset? DueAt,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? SlaDueAt);
}
