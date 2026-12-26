using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Nexus.Api.Contracts;

public sealed record SystemStatusResponse(
    HealthStatus Status,
    string Version,
    DateTimeOffset CheckedAt,
    IReadOnlyList<ComponentStatusResponse> Components);

public sealed record ComponentStatusResponse(string Name, HealthStatus Status, double DurationMs);
