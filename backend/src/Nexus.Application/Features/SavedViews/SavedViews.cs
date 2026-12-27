using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.SavedViews;

/// <param name="Filter">
/// The filters as POST accepts them, or null when they are no longer valid. Such a view can only be deleted
/// or given new filters.
/// </param>
public sealed record SavedViewItem(Guid Id, string Name, TicketCriteria? Filter, string? Sort);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SavedViewRequest(string Name, TicketCriteria Filter, string? Sort = null);

internal sealed class SavedViewRequestValidator : AbstractValidator<SavedViewRequest>
{
    public SavedViewRequestValidator()
    {
        RuleFor(r => r.Name).SingleLine(SavedView.NameMaxLength, "Enter a name.");
        RuleFor(r => r.Filter).NotNull().WithMessage("Send the filters.").SetValidator(new TicketCriteriaValidator());
        RuleFor(r => r.Sort).TicketSort();
    }
}

/// <summary>Every query starts from the views of the caller, so those of others do not exist for them.</summary>
public sealed class SavedViewHandler(IApplicationDbContext db)
{
    private const int MaxViews = 50;

    public async Task<IReadOnlyList<SavedViewItem>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var views = await db.SavedViews
            .AsNoTracking()
            .Where(v => v.UserId == userId)
            .OrderBy(v => v.Name)
            .ToListAsync(cancellationToken);

        return [.. views.Select(ToItem)];
    }

    public async Task<SavedViewItem> CreateAsync(Guid userId, SavedViewRequest request, CancellationToken cancellationToken)
    {
        if (await db.SavedViews.CountAsync(v => v.UserId == userId, cancellationToken) >= MaxViews)
        {
            throw new RequestValidationException("name", $"You can keep {MaxViews} views. Delete one first.");
        }

        var view = SavedView.Create(userId, request.Name, SavedViewFilter.Write(request.Filter), request.Sort);
        db.SavedViews.Add(view);
        await SaveAsync(view, cancellationToken);
        return ToItem(view);
    }

    public async Task<SavedViewItem> ReplaceAsync(
        Guid userId, Guid viewId, SavedViewRequest request, CancellationToken cancellationToken)
    {
        var view = await FindAsync(userId, viewId, cancellationToken);
        view.Change(request.Name, SavedViewFilter.Write(request.Filter), request.Sort);
        await SaveAsync(view, cancellationToken);
        return ToItem(view);
    }

    public async Task DeleteAsync(Guid userId, Guid viewId, CancellationToken cancellationToken)
    {
        db.SavedViews.Remove(await FindAsync(userId, viewId, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<SavedView> FindAsync(Guid userId, Guid viewId, CancellationToken cancellationToken) =>
        await db.SavedViews.SingleOrDefaultAsync(v => v.Id == viewId && v.UserId == userId, cancellationToken)
        ?? throw new NotFoundException();

    /// <summary>A unique index keeps names apart, so two requests at the same moment cannot both use one.</summary>
    private async Task SaveAsync(SavedView view, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (await db.SavedViews.AsNoTracking()
                .AnyAsync(v => v.UserId == view.UserId && v.Name == view.Name && v.Id != view.Id, cancellationToken))
            {
                throw new RequestValidationException("name", "You already have a view with this name.");
            }

            throw;
        }
    }

    private static SavedViewItem ToItem(SavedView view) =>
        new(view.Id, view.Name, SavedViewFilter.Read(view.Filter, view.Sort), view.Sort);
}

/// <summary>
/// The stored form of a view's filters. It can be older than the program that reads it, so it goes through
/// the same checks as a request. Dropping only the part that is no longer valid would show more tickets
/// than the view was made for.
/// </summary>
internal static class SavedViewFilter
{
    private static readonly TicketCriteriaValidator Validator = new();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public static string Write(TicketCriteria criteria) => JsonSerializer.Serialize(criteria, Json);

    /// <summary>Returns null when the filters or the order no longer exist.</summary>
    public static TicketCriteria? Read(string json, string? sort)
    {
        try
        {
            var criteria = JsonSerializer.Deserialize<TicketCriteria>(json, Json);
            return criteria is not null && Validator.Validate(criteria).IsValid && TicketSorting.Fields.IsValid(sort)
                ? criteria
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
