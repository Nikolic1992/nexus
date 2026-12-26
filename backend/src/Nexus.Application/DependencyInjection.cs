using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Features.Auth;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Tickets;

namespace Nexus.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, ServiceLifetime.Singleton, includeInternalTypes: true);

        services.AddScoped<PasswordVerifier>();
        services.AddScoped<RegisterHandler>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<ChangePasswordHandler>();
        services.AddScoped<SignOutEverywhereHandler>();
        services.AddScoped<GetCurrentUserHandler>();
        services.AddScoped<UpdateProfileHandler>();

        services.AddTickets();
        services.AddDirectory();

        return services;
    }

    private static void AddTickets(this IServiceCollection services)
    {
        services.AddScoped<TicketViewerReader>();
        services.AddScoped<TicketReferences>();
        services.AddScoped<TicketReader>();
        services.AddScoped<TicketFilter>();

        services.AddScoped<ListTicketsHandler>();
        services.AddScoped<CreateTicketHandler>();
        services.AddScoped<UpdateTicketHandler>();
        services.AddScoped<AssignTicketHandler>();
        services.AddScoped<ChangeTicketStatusHandler>();
        services.AddScoped<DeleteTicketHandler>();
        services.AddScoped<ListCommentsHandler>();
        services.AddScoped<AddCommentHandler>();
        services.AddScoped<ListHistoryHandler>();
        services.AddScoped<WatchTicketHandler>();
        services.AddScoped<RelatedTicketHandler>();
        services.AddScoped<UploadAttachmentHandler>();
        services.AddScoped<DownloadAttachmentHandler>();
    }

    private static void AddDirectory(this IServiceCollection services)
    {
        services.AddSingleton<ReferenceDataReader>();
        services.AddScoped<ReferenceDataHandler>();
        services.AddScoped<ListTagsHandler>();
        services.AddScoped<ListAssigneesHandler>();
        services.AddScoped<SearchRequestersHandler>();
    }
}
