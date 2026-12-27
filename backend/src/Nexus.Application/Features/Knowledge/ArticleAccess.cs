using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Knowledge;

/// <summary>
/// Who may read and change an article (ADR 0012). Everybody reads what is published. Changing follows the rule
/// for tickets: the permission says what somebody may do, and their departments say where.
/// </summary>
public static class ArticleAccess
{
    /// <summary>
    /// The one filter that decides which articles exist for someone. Every query starts from it, so a draft is
    /// neither shown nor counted for people who could not change it.
    /// </summary>
    public static IQueryable<Article> VisibleTo(this IQueryable<Article> articles, TicketViewer viewer)
    {
        var own = articles.Where(a => a.OrganizationId == viewer.OrganizationId);

        if (!viewer.May(Permissions.KnowledgeManage))
        {
            return own.Where(a => a.State == ArticleState.Published);
        }

        return viewer.SeesWholeOrganization
            ? own
            : own.Where(a => a.State == ArticleState.Published
                || (a.DepartmentId != null && viewer.DepartmentIds.Contains(a.DepartmentId.Value)));
    }

    /// <summary>An article without a department speaks for the whole organisation, so only those who see it all write one.</summary>
    public static bool MayWriteFor(this TicketViewer viewer, Guid? departmentId) =>
        viewer.May(Permissions.KnowledgeManage)
        && (departmentId is { } id ? viewer.WorksIn(id) : viewer.SeesWholeOrganization);

    public static void DemandWritingFor(this TicketViewer viewer, Guid? departmentId)
    {
        if (viewer.MayWriteFor(departmentId))
        {
            return;
        }

        throw new AccessDeniedException(
            !viewer.May(Permissions.KnowledgeManage) ? "Your role does not include this. Ask an administrator if you need it."
            : departmentId is null ? "Only administrators write articles for the whole organisation. Choose one of your departments."
            : "You can only write and change articles of departments that you work in.");
    }
}
