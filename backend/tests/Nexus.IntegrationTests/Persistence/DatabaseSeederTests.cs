using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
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
        // A database of its own: roles are shared by every organisation, and so by every other test.
        await using var host = new NexusApiFactory();
        await host.InitializeAsync();
        var managers = await host.WithDbAsync(db =>
            db.Roles.Where(r => r.Name == Roles.Manager).Select(r => r.Id).SingleAsync(Cancellation));
        await host.WithDbAsync(db => db.RolePermissions
            .Where(rp => rp.RoleId == managers && rp.Permission == Permissions.ReportsRead)
            .ExecuteDeleteAsync(Cancellation));

        await SeedAsync(new SeedOptions(), host);

        Assert.False(await host.WithDbAsync(db => db.RolePermissions
            .AnyAsync(rp => rp.RoleId == managers && rp.Permission == Permissions.ReportsRead, Cancellation)));
    }

    /// <summary>Uses a database of its own, because it fills the default organisation.</summary>
    [Fact]
    public async Task Demonstration_data_comes_only_with_demonstration_accounts_and_only_once()
    {
        await using var host = new NexusApiFactory();
        await host.InitializeAsync();
        await SeedAsync(new SeedOptions { AdminEmail = BrowserClient.NewEmail(), AdminPassword = BrowserClient.Password }, host);
        Assert.Equal((1, 0, 0, 0), await CountAsync());

        var demo = new SeedOptions { DemoPassword = BrowserClient.Password };
        await SeedAsync(demo, host);
        var seeded = await CountAsync();
        await SeedAsync(demo, host);

        Assert.Equal((14, 15, 33, 9), seeded);
        Assert.Equal(seeded, await CountAsync());
        await host.WithDbAsync(async db =>
        {
            var tickets = await db.Tickets.AsNoTracking().OrderBy(t => t.Number).ToListAsync(Cancellation);
            Assert.Equal(tickets.OrderBy(t => t.CreatedAt).Select(t => t.Id), tickets.Select(t => t.Id));
            Assert.All(tickets, t =>
            {
                Assert.NotNull(t.CategoryId);
                Assert.True(t.UpdatedAt >= t.CreatedAt && t.UpdatedAt <= DateTimeOffset.UtcNow, t.Subject);
            });
            Assert.False(await db.TicketHistory.AnyAsync(h => h.OccurredAt > DateTimeOffset.UtcNow, Cancellation));
            Assert.Empty(await db.OutboxMessages.ToListAsync(Cancellation));
            Assert.Empty(await db.AutomationEvents.ToListAsync(Cancellation));

            var articles = await db.Articles.AsNoTracking().ToListAsync(Cancellation);
            Assert.Equal(2, articles.Count(a => a.State == ArticleState.Draft));
            Assert.Single(articles, a => a.DepartmentId is null);
            Assert.All(articles, a =>
            {
                Assert.Equal(a.DepartmentId is null, a.CategoryId is null);
                Assert.True(a.CreatedAt < DateTimeOffset.UtcNow.AddDays(-1) && a.UpdatedAt == a.CreatedAt, a.Title);
            });

            // The invented past is settled, so the background job finds nothing to announce on its first pass.
            var now = DateTimeOffset.UtcNow;
            var targets = await db.SlaTracking.AsNoTracking().ToListAsync(Cancellation);
            Assert.Equal(33, targets.Select(t => t.TicketId).Distinct().Count());
            Assert.DoesNotContain(targets, t =>
                t.CompletedAt is null && t.BreachedAt is null && (t.DueAt <= now || (t.WarnAt <= now && t.WarnedAt is null)));
            Assert.Contains(targets, t => t.BreachedAt is not null);
            Assert.Contains(targets, t => t.BreachedAt is null && t.CompletedAt is not null);
            return true;
        });

        using var agent = new BrowserClient(host);
        await agent.LoginAsync("agent@nexus.example");
        Assert.True((await agent.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets?assignee=me")).TotalCount > 3);

        async Task<(int Users, int Members, int Tickets, int Articles)> CountAsync() => await host.WithDbAsync(async db => (
            await db.Users.CountAsync(Cancellation),
            await db.TeamMembers.CountAsync(Cancellation),
            await db.Tickets.CountAsync(Cancellation),
            await db.Articles.CountAsync(Cancellation)));
    }

    [Fact]
    public async Task Teams_and_categories_an_administrator_removed_do_not_come_back()
    {
        await using var host = new NexusApiFactory();
        await host.InitializeAsync();
        await host.WithDbAsync(db => db.Teams.Where(t => t.Name == "Payroll").ExecuteDeleteAsync(Cancellation));
        await host.WithDbAsync(db => db.TicketCategories.Where(c => c.Name == "Leave").ExecuteDeleteAsync(Cancellation));

        await SeedAsync(new SeedOptions(), host);

        Assert.False(await host.WithDbAsync(db => db.Teams.AnyAsync(t => t.Name == "Payroll", Cancellation)));
        Assert.False(await host.WithDbAsync(db => db.TicketCategories.AnyAsync(c => c.Name == "Leave", Cancellation)));
    }

    private async Task SeedAsync(SeedOptions options, NexusApiFactory? host = null)
    {
        await using var scope = (host ?? factory).Services.CreateAsyncScope();
        await ActivatorUtilities
            .CreateInstance<DatabaseSeeder>(scope.ServiceProvider, Options.Create(options))
            .SeedAsync(Cancellation);
    }
}
