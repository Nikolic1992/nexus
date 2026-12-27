using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>Filters and an order of the ticket list that somebody keeps under a name. Belongs to one person.</summary>
public sealed class SavedView : Entity, IAuditable
{
    public const int NameMaxLength = 60;
    public const int SortMaxLength = 100;

    private SavedView() { }

    public Guid UserId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>
    /// JSON. The filters of the list change over time, so whoever reads this has to check whether it is
    /// still valid.
    /// </summary>
    public string Filter { get; private set; } = null!;

    public string? Sort { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static SavedView Create(Guid userId, string name, string filter, string? sort)
    {
        var view = new SavedView { UserId = userId };
        view.Change(name, filter, sort);
        return view;
    }

    public void Change(string name, string filter, string? sort)
    {
        Name = Guard.Text(name, NameMaxLength, "saved_view.invalid_name", "Name");
        Filter = filter;
        Sort = sort;
    }
}
