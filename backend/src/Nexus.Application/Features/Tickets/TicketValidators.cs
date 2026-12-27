using System.Text.RegularExpressions;
using FluentValidation;
using Nexus.Application.Common;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Tickets;

internal sealed class CreateTicketRequestValidator : AbstractValidator<CreateTicketRequest>
{
    public CreateTicketRequestValidator()
    {
        RuleFor(r => r.Subject).TicketSubject();
        RuleFor(r => r.Description).TicketDescription();
        RuleFor(r => r.DepartmentId).NotEmpty().WithMessage("Choose a department.");
        RuleFor(r => r.Priority).IsInEnum().WithMessage("Choose a priority.");
        RuleFor(r => r.Tags).TicketTags();
    }
}

internal sealed class UpdateTicketRequestValidator : AbstractValidator<UpdateTicketRequest>
{
    public UpdateTicketRequestValidator()
    {
        RuleFor(r => r.Version).TicketVersion();
        When(r => r.Subject is not null, () => RuleFor(r => r.Subject!).TicketSubject());
        When(r => r.Description is not null, () => RuleFor(r => r.Description!).TicketDescription());
        RuleFor(r => r.Priority).IsInEnum().WithMessage("Choose a priority.");
        RuleFor(r => r.Tags).TicketTags();
    }
}

internal sealed class AssignTicketRequestValidator : AbstractValidator<AssignTicketRequest>
{
    public AssignTicketRequestValidator() => RuleFor(r => r.Version).TicketVersion();
}

internal sealed class ChangeTicketStatusRequestValidator : AbstractValidator<ChangeTicketStatusRequest>
{
    public ChangeTicketStatusRequestValidator()
    {
        RuleFor(r => r.Version).TicketVersion();
        RuleFor(r => r.Status).IsInEnum().WithMessage("Choose a status.");
    }
}

internal sealed class AddCommentRequestValidator : AbstractValidator<AddCommentRequest>
{
    public AddCommentRequestValidator()
    {
        RuleFor(r => r.Body).MultiLine(TicketComment.BodyMaxLength, "Write a message.");
        RuleFor(r => r.Mentions)
            .Must((request, mentions) => mentions is not { Count: > 0 } || request.IsInternal)
            .WithMessage("Only an internal note can mention colleagues.")
            .Must(mentions => mentions is null || mentions.Count <= AddCommentRequest.MaxMentions)
            .WithMessage($"Mention {AddCommentRequest.MaxMentions} people or fewer.");
    }
}

internal sealed class AddRelatedTicketRequestValidator : AbstractValidator<AddRelatedTicketRequest>
{
    public AddRelatedTicketRequestValidator() => RuleFor(r => r.Number)
        .Must(number => number is not null && TicketNumber.TryParse(number, out _))
        .WithMessage("Enter a ticket number such as NEX-000128.");
}

internal static partial class TicketRules
{
    public static IRuleBuilderOptions<T, string> TicketSubject<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.SingleLine(Ticket.SubjectMaxLength, "Enter a subject.");

    public static IRuleBuilderOptions<T, string> TicketDescription<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.MultiLine(Ticket.DescriptionMaxLength, "Describe the request.");

    /// <summary>An omitted version arrives as 0, which no ticket has.</summary>
    public static IRuleBuilderOptions<T, int> TicketVersion<T>(this IRuleBuilderInitial<T, int> rule) =>
        rule.GreaterThan(0).WithMessage("Send the version of the ticket that the change is based on.");

    // One message for the whole list, so that it appears next to the one input that holds all tags.
    public static IRuleBuilderOptions<T, IReadOnlyList<string>?> TicketTags<T>(
        this IRuleBuilderInitial<T, IReadOnlyList<string>?> rule) => rule
        .Cascade(CascadeMode.Stop)
        .Must(tags => tags is null || tags.Count <= Ticket.MaxTags).WithMessage($"Use {Ticket.MaxTags} tags or fewer.")
        .Must(tags => tags is null || tags.All(tag => tag is not null && WellFormedTag().IsMatch(Tag.Normalize(tag))))
        .WithMessage($"Use letters, digits, spaces, dots, dashes or underscores, up to {Tag.NameMaxLength} characters per tag.");

    [GeneratedRegex(@"\A[\p{L}\p{N}][\p{L}\p{M}\p{N} ._-]{0,29}\z")]
    private static partial Regex WellFormedTag();
}
