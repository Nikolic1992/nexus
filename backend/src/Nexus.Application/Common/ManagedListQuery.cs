using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Nexus.Application.Common;

/// <summary>A page of one of the lists that administrators keep. They share the shape and not the sort fields.</summary>
public abstract record ManagedListQuery : IPagedQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    /// <summary>For example "-updatedAt". A minus sign means descending.</summary>
    public string? Sort { get; init; }
}

internal static class ManagedLists
{
    public static void Managed<TQuery, TRow>(this AbstractValidator<TQuery> validator, SortMap<TRow> fields)
        where TQuery : ManagedListQuery
    {
        validator.Paged();
        validator.RuleFor(q => q.Sort)
            .Must(fields.IsValid).WithMessage($"Sort by up to three of: {string.Join(", ", fields.Names)}.");
    }
}

internal static class VersionCheck
{
    /// <summary>
    /// Refuses a change that was based on an older version. Two that both pass are told apart by the
    /// concurrency token when they save.
    /// </summary>
    public static void Ensure(int current, int sent)
    {
        if (current != sent)
        {
            throw new DbUpdateConcurrencyException($"Version {sent} was sent, but the record is at {current}.");
        }
    }
}
