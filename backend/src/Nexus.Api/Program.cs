using System.Globalization;
using Nexus.Api.Extensions;
using Nexus.Application;
using Nexus.Infrastructure;
using Nexus.Infrastructure.Caching;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "nexus-api")
        .Filter.ByExcluding(entry => RedisOutageLog.IsNoise(
            (entry.Properties.GetValueOrDefault(Constants.SourceContextPropertyName) as ScalarValue)?.Value as string, entry.Exception));

    if (builder.Environment.IsDevelopment())
    {
        configuration.WriteTo.Console(
            outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {CorrelationId}{NewLine}{Exception}",
            formatProvider: CultureInfo.InvariantCulture);
    }
    else
    {
        configuration.WriteTo.Console(new RenderedCompactJsonFormatter());
    }
});

// The name of the server helps nobody but those who look for its weaknesses.
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApi(builder.Configuration);
builder.Services.AddTelemetry(builder.Configuration);

var app = builder.Build();

if (await app.TryRunDatabaseCommandAsync(args))
{
    return;
}

app.UseApiPipeline();

await app.RunAsync();
