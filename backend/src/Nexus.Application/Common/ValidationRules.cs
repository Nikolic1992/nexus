using FluentValidation;

namespace Nexus.Application.Common;

internal static class ValidationRules
{
    /// <summary>Text that people type into one line.</summary>
    public static IRuleBuilderOptions<T, string> SingleLine<T>(
        this IRuleBuilderInitial<T, string> rule, int maxLength, string whenEmpty) => rule
        .Cascade(CascadeMode.Stop)
        .Must(text => !string.IsNullOrWhiteSpace(text)).WithMessage(whenEmpty)
        .Must(text => text.Trim().Length <= maxLength).WithMessage($"Use {maxLength:N0} characters or fewer.")
        .Must(text => !text.Any(char.IsControl)).WithMessage("Remove line breaks and other control characters.");

    public static IRuleBuilderOptions<T, string> MultiLine<T>(
        this IRuleBuilderInitial<T, string> rule, int maxLength, string whenEmpty) => rule
        .Cascade(CascadeMode.Stop)
        .Must(text => !string.IsNullOrWhiteSpace(text)).WithMessage(whenEmpty)
        .Must(text => text.Trim().Length <= maxLength).WithMessage($"Use {maxLength:N0} characters or fewer.")
        .Must(IsPrintable).WithMessage("Remove control characters from the text.");

    public static void Paged<T>(this AbstractValidator<T> validator)
        where T : IPagedQuery
    {
        validator.RuleFor(q => q.Page)
            .InclusiveBetween(1, Paging.MaxPage).WithMessage($"Use a page from 1 to {Paging.MaxPage}.");
        validator.RuleFor(q => q.PageSize)
            .InclusiveBetween(1, Paging.MaxPageSize).WithMessage($"Use a page size from 1 to {Paging.MaxPageSize}.");
    }

    /// <summary>PostgreSQL cannot store a NUL character, and the others have no place in a message.</summary>
    public static bool IsPrintable(string text) => !text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));
}
