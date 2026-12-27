using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Nexus.Application.Identity;
using Nexus.Infrastructure.Persistence;

namespace Nexus.IntegrationTests.Infrastructure;

internal static class HostExtensions
{
    /// <summary>A second host on the same database whose clock the test controls.</summary>
    public static WebApplicationFactory<Program> WithClock(this NexusApiFactory factory, FakeTimeProvider clock) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));

    public static async Task<T> WithDbAsync<T>(this WebApplicationFactory<Program> host, Func<NexusDbContext, Task<T>> action)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<NexusDbContext>());
    }

    /// <summary>
    /// Changes the row and nothing else, for tests that need a certain role or want to see what happens without
    /// the rest of what the user administration does.
    /// </summary>
    public static async Task SetRoleAsync(this WebApplicationFactory<Program> host, Guid userId, string role)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(userId.ToString()));
        Assert.True((await users.RemoveFromRolesAsync(user, await users.GetRolesAsync(user))).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
    }
}
