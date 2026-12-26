using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Persistence;

public sealed class AuditTimestampTests(NexusApiFactory factory)
{
    [Fact]
    public async Task Updating_moves_UpdatedAt_and_preserves_CreatedAt()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var created = new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(created);

        await using var host = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock)));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NexusDbContext>();

        var organization = Organization.Create("Clock Test", $"clock-{Guid.NewGuid():N}", "Etc/UTC");
        db.Organizations.Add(organization);
        await db.SaveChangesAsync(cancellation);

        clock.Advance(TimeSpan.FromHours(3));
        db.Entry(organization).Property(o => o.Name).CurrentValue = "Clock Test, renamed";
        await db.SaveChangesAsync(cancellation);

        var stored = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == organization.Id, cancellation);
        Assert.Equal(created, stored.CreatedAt);
        Assert.Equal(created.AddHours(3), stored.UpdatedAt);
    }
}
