using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Features.Auth;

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

        return services;
    }
}
