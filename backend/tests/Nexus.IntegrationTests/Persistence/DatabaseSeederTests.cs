using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Application.Identity;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Persistence;

public sealed class DatabaseSeederTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_configured_passwords_no_account_is_created()
    {
        await SeedAsync(new SeedOptions { AdminEmail = "nobody@nexus.example" });

        Assert.False(await factory.WithDbAsync(db => db.Users.AnyAsync(u => u.Email == "nobody@nexus.example", Cancellation)));
    }

    [Fact]
    public async Task Configured_accounts_get_their_role_and_are_not_changed_by_a_second_run()
    {
        var email = BrowserClient.NewEmail();
        await SeedAsync(new SeedOptions { AdminEmail = email, AdminPassword = BrowserClient.Password });
        await SeedAsync(new SeedOptions { AdminEmail = email, AdminPassword = "some other password" });
        using var browser = new BrowserClient(factory);

        var user = await browser.LoginAsync(email);

        Assert.Equal([Roles.SuperAdmin], user.Roles);
        Assert.Equal(Permissions.All.Order(StringComparer.Ordinal), user.Permissions.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Permissions_an_administrator_removed_do_not_come_back()
    {
        // Manager is not used with this permission by any other test.
        var managers = await factory.WithDbAsync(db =>
            db.Roles.Where(r => r.Name == Roles.Manager).Select(r => r.Id).SingleAsync(Cancellation));
        await factory.WithDbAsync(db => db.RolePermissions
            .Where(rp => rp.RoleId == managers && rp.Permission == Permissions.ReportsRead)
            .ExecuteDeleteAsync(Cancellation));

        await SeedAsync(new SeedOptions());

        Assert.False(await factory.WithDbAsync(db => db.RolePermissions
            .AnyAsync(rp => rp.RoleId == managers && rp.Permission == Permissions.ReportsRead, Cancellation)));
    }

    private async Task SeedAsync(SeedOptions options)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await new DatabaseSeeder(
            services.GetRequiredService<NexusDbContext>(),
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<RoleManager<ApplicationRole>>(),
            Options.Create(options)).SeedAsync(Cancellation);
    }
}
