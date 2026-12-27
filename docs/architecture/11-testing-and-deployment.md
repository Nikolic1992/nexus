# 11. Testing and deployment

[← Security](10-security-architecture.md) · Next: [Glossary](12-project-glossary.md)

## Tests at a glance

| Suite | Folder | Test methods | Needs |
| --- | --- | --: | --- |
| Backend unit tests | [Nexus.UnitTests/](../../backend/tests/Nexus.UnitTests/) | 93 | Nothing |
| Backend integration tests | [Nexus.IntegrationTests/](../../backend/tests/Nexus.IntegrationTests/) | 303 | PostgreSQL and Redis |
| Frontend tests | next to the code, `*.test.ts` and `*.test.tsx` | about 270 | Nothing |

Counted in the source, by `[Fact]` and `[Theory]`, and by `it` and `test`. One method can run with many inputs, so a test run reports more. **The suites were not run for this document.**

```mermaid
flowchart TB
    U["Unit tests<br/>pure rules: status, SLA, calendar, CSV"]
    C["Component and page tests<br/>real routes, stubbed network"]
    I["Integration tests<br/>real API, PostgreSQL, Redis"]
    E["Browser end-to-end tests<br/>NOT IMPLEMENTED"]
    U --> I
    C --> E
    I --> E
```

## Component: backend tests

1. **What is it?** Programs that check the program. *Unit tests* check one class; *integration tests* check the whole API through HTTP.
2. **Why does it exist?** So that you can change code without fear.
3. **What problem does it solve?** Many important things here, such as locks, indexes and `jsonb`, exist only in a real PostgreSQL. A fake database would prove nothing about them.
4. **Which components does it talk to?** Integration tests start the real `Program` in memory.
5. **Which files implement it?** [NexusApiFactory.cs](../../backend/tests/Nexus.IntegrationTests/Infrastructure/NexusApiFactory.cs), [BrowserClient.cs](../../backend/tests/Nexus.IntegrationTests/Infrastructure/BrowserClient.cs), [TcpProxy.cs](../../backend/tests/Nexus.IntegrationTests/Infrastructure/TcpProxy.cs), [ProbeController.cs](../../backend/tests/Nexus.IntegrationTests/Infrastructure/ProbeController.cs).
6. **What happens when it runs?** `NexusApiFactory` creates a database `nexus_test_...`, runs all migrations, seeds it, and removes it at the end. Workers are switched off (`Automation:Enabled = false`), and tests about them start the jobs themselves.
7. **Analogy.** Unit tests check the brakes on a bench; integration tests drive the car.
8. **What to learn next.** xUnit v3, `WebApplicationFactory`, arrange-act-assert, `TimeProvider`.

Good tests to read first:

| Test | Teaches |
| --- | --- |
| [TicketTests.cs](../../backend/tests/Nexus.UnitTests/Domain/TicketTests.cs) | The rules of a ticket |
| [WorkingCalendarTests.cs](../../backend/tests/Nexus.UnitTests/Sla/WorkingCalendarTests.cs) | Working time with holidays and clock changes |
| [SessionTests.cs](../../backend/tests/Nexus.IntegrationTests/Auth/SessionTests.cs) | Refresh token rotation and theft |
| [TicketConcurrencyTests.cs](../../backend/tests/Nexus.IntegrationTests/Tickets/TicketConcurrencyTests.cs) | Conflicts and idempotency |
| [EndpointAccessTests.cs](../../backend/tests/Nexus.IntegrationTests/Auth/EndpointAccessTests.cs) | Which role may call what |
| [OutboxTests.cs](../../backend/tests/Nexus.IntegrationTests/Operations/OutboxTests.cs) | Failures and retries |
| [RedisOutageTests.cs](../../backend/tests/Nexus.IntegrationTests/Caching/RedisOutageTests.cs) | Life without Redis |

## Component: frontend tests

1. **What is it?** Tests with Vitest, Testing Library and *jsdom*, an imitation of a browser.
2. **Why does it exist?** To check screens the way a person uses them: find a button by its name, press it, read the result.
3. **What problem does it solve?** Errors in routing, forms and the cache appear before the release.
4. **Which components does it talk to?** The real routes, providers and API client. Only `fetch` is replaced.
5. **Which files implement it?** [render-app.tsx](../../frontend/src/test/render-app.tsx), [setup.ts](../../frontend/src/test/setup.ts), for example [auth-flow.test.tsx](../../frontend/src/features/auth/auth-flow.test.tsx).
6. **What happens when it runs?** `renderApp(path)` starts the app at an address, and `stubFetch` answers its requests.
7. **Analogy.** A flight simulator.
8. **What to learn next.** Testing Library queries, `vi.fn`, why testing details of implementation is fragile.

**NOT IMPLEMENTED:** automated end-to-end tests with a real browser and the real API together. [roadmap.md](../../docs/roadmap.md) mentions checks in a real browser, but the repository contains no such suite.

## Component: continuous integration

1. **What is it?** *CI* runs all checks on a clean machine after each push to `main` and for each pull request.
2. **Why does it exist?** "It works on my computer" is not enough.
3. **What problem does it solve?** Broken code is noticed before others build on it.
4. **Which components does it talk to?** GitHub Actions starts PostgreSQL 17 and Redis 8 as containers.
5. **Which files implement it?** [ci.yml](../../.github/workflows/ci.yml).
6. **What happens when it runs?** Two jobs run side by side, as shown below.
7. **Analogy.** Quality control at the end of the production line.
8. **What to learn next.** GitHub Actions, service containers.

```mermaid
flowchart LR
    P["Push to main<br/>or pull request"] --> B1
    P --> F1
    subgraph Backend["Job: backend"]
        B1["restore"] --> B2["format check"] --> B3["build, Release"] --> B4["unit tests"] --> B5["integration tests"]
    end
    subgraph Frontend["Job: frontend"]
        F1["npm ci"] --> F2["format, lint, types"] --> F3["tests"] --> F4["build"] --> F5["npm audit"]
    end
    B5 --> X["Deployment<br/>NOT IMPLEMENTED"]
    F5 --> X
```

There is no **CD** (continuous deployment): the workflow has only read permission and publishes nothing. Whether the latest run succeeded is **UNKNOWN** here.

## The local environment

```mermaid
flowchart LR
    Dev["Browser<br/>localhost:5174"] --> Vite["Vite dev server"]
    Vite -->|"/api"| Api["dotnet run<br/>localhost:5080"]
    Api --> Pg[("PostgreSQL")]
    Api --> Rd[("Redis or Garnet")]
    subgraph Infra["One of the two"]
        Compose["docker compose"]
        Script["infra.ps1, Windows without Docker"]
    end
    Infra -.->|starts| Pg
    Infra -.->|starts| Rd
```

- [docker-compose.yml](../../docker-compose.yml) contains **only** PostgreSQL and Redis, reachable from this computer only. The API and web app run directly, so that changes appear quickly.
- [infra.ps1](../../scripts/infra.ps1) does the same without Docker and uses Microsoft Garnet in place of Redis.
- [setup.ps1](../../scripts/setup.ps1) prepares a fresh copy. The steps are in the [README.md](../../README.md).

## Deployment architecture

What the repository supports, taken from [nginx.conf](../../deploy/nginx.conf) and the code. This is an **example**; [README.md](../../README.md) says that the nginx file has not been run on a real server.

```mermaid
flowchart TB
    U["Browser"] -->|"HTTPS 443"| N["nginx"]
    N -->|"files"| S["frontend/dist"]
    N -->|"/api/"| A["Nexus.Api on 127.0.0.1:5080"]
    A --> P[("PostgreSQL 17")]
    A --> R[("Redis 8")]
    A --> F["Attachment folder"]
    M["Release step:<br/>Nexus.Api --migrate"] --> P
```

Rules that follow from the code:

1. Run `--migrate` before the new version. Instances never do it themselves.
2. `FileStorage:RootPath` must be an absolute path that survives restarts. Several instances need a *shared* folder.
3. Set `ReverseProxy:TrustedAddresses`, or all users share one rate limit.
4. The browser must see one origin, or the refresh cookie does not work.
5. `/health/live` says that the process runs. `/health/ready` also checks PostgreSQL and Redis.

| Item | Status |
| --- | --- |
| Dockerfile for the API or web app | **NOT IMPLEMENTED** |
| Automatic deployment | **NOT IMPLEMENTED** |
| Kubernetes, Terraform or similar | **NOT IMPLEMENTED** |
| Backups of database and attachments | **NOT IMPLEMENTED** in the repository |
| Real production environment | **UNKNOWN** |

## Watching a running system

| Tool | What it gives | File |
| --- | --- | --- |
| Serilog | Structured logs with the correlation id; JSON outside Development | [Program.cs](../../backend/src/Nexus.Api/Program.cs) |
| OpenTelemetry | Traces and metrics, only if `OTEL_EXPORTER_OTLP_ENDPOINT` is set | [Telemetry.cs](../../backend/src/Nexus.Api/Extensions/Telemetry.cs) |
| Own metrics | `nexus.work.done`, `nexus.work.failed`, `nexus.work.delay`, `nexus.cleanup.removed` | [NexusTelemetry.cs](../../backend/src/Nexus.Application/Common/NexusTelemetry.cs) |
| System status page | Database and cache, for people | [SystemController.cs](../../backend/src/Nexus.Api/Controllers/SystemController.cs) |
| Failed work page | Events that need a decision | [AdminController.cs](../../backend/src/Nexus.Api/Controllers/AdminController.cs) |

Dashboards and alerts are **NOT IMPLEMENTED**; the repository only sends the data.
