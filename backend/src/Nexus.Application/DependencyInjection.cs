using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Auth;
using Nexus.Application.Features.Automation;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Knowledge;
using Nexus.Application.Features.Messaging;
using Nexus.Application.Features.Notifications;
using Nexus.Application.Features.Operations;
using Nexus.Application.Features.Reports;
using Nexus.Application.Features.SavedViews;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;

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
        services.AddDashboard();
        services.AddScoped<SavedViewHandler>();
        services.AddScoped<ArticleHandler>();
        services.AddSla();
        services.AddOperations();
        services.AddAdministration();
        services.AddNotifications();
        services.AddReports();

        return services;
    }

    private static void AddTickets(this IServiceCollection services)
    {
        services.AddScoped<TicketViewerReader>();
        services.AddScoped<TicketReferences>();
        services.AddScoped<TicketReader>();
        services.AddScoped<TicketFilter>();

        services.AddScoped<ListTicketsHandler>();
        services.AddScoped<ListQueuesHandler>();
        services.AddScoped<ExportTicketsHandler>();
        services.AddScoped<BulkTicketsHandler>();
        services.AddScoped<CreateTicketHandler>();
        services.AddScoped<UpdateTicketHandler>();
        services.AddScoped<AssignTicketHandler>();
        services.AddScoped<ChangeTicketStatusHandler>();
        services.AddScoped<DeleteTicketHandler>();
        services.AddScoped<ListCommentsHandler>();
        services.AddScoped<AddCommentHandler>();
        services.AddScoped<SearchColleaguesHandler>();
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
        services.AddScoped<ListCustomersHandler>();
    }

    private static void AddDashboard(this IServiceCollection services)
    {
        services.AddSingleton<DashboardCache>();
        services.AddScoped<DashboardSummaryHandler>();
        services.AddScoped<DashboardTrendsHandler>();
        services.AddScoped<DashboardBreakdownsHandler>();
        services.AddScoped<DashboardPerformanceHandler>();
        services.AddScoped<DashboardWorkloadHandler>();
        services.AddScoped<DashboardActivityHandler>();
    }

    private static void AddSla(this IServiceCollection services)
    {
        services.AddScoped<SlaTracker>();
        services.AddScoped<SlaMonitor>();
        services.AddScoped<AutomationRunner>();

        services.AddScoped<BusinessHoursHandler>();
        services.AddScoped<SlaPolicyHandler>();
        services.AddScoped<WorkflowRuleHandler>();
    }

    private static void AddOperations(this IServiceCollection services)
    {
        services.AddScoped<AuditTrail>();
        services.AddScoped<ListAuditLogHandler>();
        services.AddScoped<FailedWorkHandler>();

        services.AddScoped<OutboxDispatcher>();
        // Whoever has to hear about events is added here.
        services.AddScoped<IOutboxConsumer, TicketAuditConsumer>();
        services.AddScoped<IOutboxConsumer, TicketNotifier>();
    }

    private static void AddAdministration(this IServiceCollection services)
    {
        services.AddScoped<AccessGuard>();
        services.AddScoped<TicketRelease>();
        services.AddScoped<UserHandler>();
        services.AddScoped<RoleHandler>();
        services.AddScoped<DepartmentHandler>();
        services.AddScoped<TeamHandler>();
        services.AddScoped<CategoryHandler>();
        services.AddScoped<SettingsHandler>();
    }

    private static void AddNotifications(this IServiceCollection services)
    {
        services.AddScoped<NotificationHandler>();
        // Another way to reach people is added here.
        services.AddScoped<INotificationChannel, InAppChannel>();
    }

    private static void AddReports(this IServiceCollection services)
    {
        services.AddScoped<ServiceReportHandler>();
        services.AddScoped<AgentReportHandler>();
        services.AddScoped<TrendReportHandler>();
    }
}
