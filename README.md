# NEXUS

**One workspace. Every request. Complete visibility.**

NEXUS is an enterprise service management and ticketing platform for IT, HR, Finance, Operations and Customer Support teams.

> **Status: Phase 8b complete, Phase 9 remains.** Accounts, roles and the ticket workspace work end to end: create, search, assign, discuss, resolve and reopen. The Overview page shows figures, trends and workload for a chosen period, and every figure opens the tickets behind it. Lists can be arranged, saved as views, changed in bulk and exported as CSV, and every page has a search across all tickets. Response and resolution targets run in business hours, with countdowns, escalation and workflow rules that administrators manage. People are notified about what concerns them. Administrators manage users, roles, departments, teams and categories, and managers have reports. A knowledge base holds help articles, and suggests them to people who are writing a ticket. An audit log records who did what, and events are delivered reliably in the background. There is no email delivery. See the [roadmap](docs/roadmap.md).

## Stack

| Layer | Technology |
| --- | --- |
| Web | React 19, TypeScript (strict), Vite, Tailwind CSS 4, shadcn/ui, TanStack Query, Table and Form, Zod |
| API | .NET 10, ASP.NET Core controllers, EF Core 10, Serilog, OpenAPI |
| Data | PostgreSQL 17 (Supabase when hosted), Redis |
| Tests | xUnit v3 against real PostgreSQL and Redis; Vitest and React Testing Library |

## Run it locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Node.js 22.22 or later. Docker is optional on Windows.

```powershell
# 1. Create .env with generated secrets, store them in .NET user secrets, install packages
powershell -ExecutionPolicy Bypass -File scripts/setup.ps1

# 2. Start PostgreSQL and Redis: choose one
docker compose up -d
powershell -ExecutionPolicy Bypass -File scripts/infra.ps1 start    # Windows without Docker

# 3. Create the schema and the starting data
dotnet run --project backend/src/Nexus.Api -- --migrate --seed

# 4. Run the API and the web app, each in its own terminal
dotnet run --project backend/src/Nexus.Api
npm run dev --prefix frontend
```

| Address | What it is |
| --- | --- |
| http://localhost:5174 | Web app |
| http://localhost:5080/swagger | API documentation (Development only) |
| http://localhost:5080/health/ready | Readiness probe: 503 when the database is unreachable |
| http://localhost:5080/health/live | Liveness probe: the process is running |

### Sign in

`--seed` creates one demonstration account per role. They share the password stored as `DEMO_PASSWORD` in your `.env`, which is generated on your machine and never committed.

| Email | Role |
| --- | --- |
| `superadmin@nexus.example` | SuperAdmin |
| `admin@nexus.example` | Admin |
| `manager@nexus.example` | Manager |
| `agent@nexus.example` | Agent |
| `requester@nexus.example` | Requester |

The agent and the manager work in IT Support; the administrators see every department. `--seed` also adds a few colleagues in other departments about 30 example tickets and nine help articles, once. Office hours, two SLA policies and one workflow rule are added while there are none: critical IT tickets go to the IT Escalation team. It never adds demonstration data without a demo password.

You can also register, which creates a Requester. An administrator can then give the account another role under **Administration → Users**. Safari refuses the sign-in cookie on `http://localhost`; use Chrome, Edge or Firefox for local development.

### After updating the code

Stop the API and the web app, then repeat steps 1, 3 and 4. Setup keeps existing values in `.env` and adds new ones.

`infra.ps1` downloads the official portable PostgreSQL (about 330 MB, once) and runs [Microsoft Garnet](https://microsoft.github.io/garnet/) as the Redis-compatible cache. Both live in `%LOCALAPPDATA%\nexus-dev` and listen on loopback only. Stop them with `scripts/infra.ps1 stop`.

<details>
<summary>Setting up on macOS or Linux</summary>

Copy `.env.example` to `.env`, replace the password placeholder, run `docker compose up -d`, then:

```bash
cd backend/src/Nexus.Api
dotnet user-secrets set "ConnectionStrings:Database" "Host=127.0.0.1;Port=5432;Database=nexus;Username=nexus;Password=<from .env>"
dotnet user-secrets set "ConnectionStrings:Redis" "127.0.0.1:6379"
dotnet user-secrets set "Auth:SigningKey" "$(openssl rand -base64 32)"
dotnet user-secrets set "Seed:DemoPassword" "<at least 12 characters>"
cd ../../.. && dotnet tool restore && npm ci --prefix frontend
```

</details>

## Everyday commands

| Task | Command |
| --- | --- |
| Backend build | `dotnet build backend/Nexus.sln` |
| Backend tests | `dotnet test --solution backend/Nexus.sln` (infrastructure must be running) |
| Backend formatting | `dotnet format backend/Nexus.sln` |
| Frontend checks | `npm run typecheck`, `npm run lint`, `npm test`, `npm run build` (in `frontend/`) |
| Frontend formatting | `npm run format` |
| Add a migration | `dotnet ef migrations add <Name> -p backend/src/Nexus.Infrastructure -s backend/src/Nexus.Api -o Persistence/Migrations` |

Integration tests create a uniquely named database on the configured server and drop it afterwards. They do not touch development data.

## Configuration

The API refuses to start without these settings. Development reads them from .NET user secrets; everywhere else, use environment variables.

| Setting | Environment variable |
| --- | --- |
| `ConnectionStrings:Database` | `ConnectionStrings__Database` |
| `ConnectionStrings:Redis` | `ConnectionStrings__Redis` |
| `Auth:SigningKey`, Base64 of at least 32 random bytes | `Auth__SigningKey` |
| `FileStorage:RootPath`, absolute path of the folder for attachments. Optional in Development | `FileStorage__RootPath` |

| Optional setting | Purpose |
| --- | --- |
| `Seed__AdminEmail`, `Seed__AdminPassword` | Used by `--seed` to create the first SuperAdmin of a hosted installation |
| `Seed__DemoPassword` | Creates the demonstration accounts. Leave it unset when hosting |
| `ReverseProxy__TrustedAddresses__0` | Address of your reverse proxy. Without it, all users behind the proxy share one sign-in rate limit |
| `RateLimiting__CredentialAttemptsPerMinute` | Password attempts per IP address, 30 by default |
| `RateLimiting__SubmissionsPerMinute` | New tickets and replies per person, 60 by default |
| `RateLimiting__UploadsPerMinute` | Uploads per person, 30 by default |
| `Automation__Enabled` | `false` keeps this instance from running the background jobs: workflow rules, escalations, breach detection, delivery of events, notifications and clean-up. At least one instance has to |
| `Automation__IntervalSeconds` | Pause between two passes of these jobs, 5 by default |
| `Cleanup__IntervalMinutes`, `Cleanup__DeliveredMessageDays`, `Cleanup__RuleRunDays`, `Cleanup__NotificationDays` | How often old rows are removed (60 minutes), and how long delivered events (7 days), runs of workflow rules (90 days) and notifications (90 days) are kept |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Address of an OpenTelemetry collector, such as `http://localhost:4317`. Without it, no traces or metrics are collected. The other `OTEL_…` variables work as well |

Without `FileStorage:RootPath`, Development stores attachments in `%LOCALAPPDATA%\nexus-dev\attachments`. When hosting, the folder must survive restarts and be backed up ([ADR 0008](docs/adr/0008-attachment-storage.md)).

When hosting, serve the site over HTTPS with the web app and `/api` on one host name, and have the proxy pass on the original `Host` header.

Set `NEXUS_API_URL` to point the Vite proxy at an API other than `http://localhost:5080`.

### Using Supabase

1. Create a project and open **Connect**. Use the **session pooler** string (port 5432). The transaction pooler (port 6543) breaks prepared statements and session state.
2. Download the CA certificate from the database settings, and connect with `SSL Mode=VerifyFull;Root Certificate=<path>`.
3. Set `ConnectionStrings__Database`, `Auth__SigningKey`, `FileStorage__RootPath` and the two `Seed__Admin…` variables, then run the API once with `--migrate --seed`.
4. Leave the `nexus` schema out of **Exposed schemas** in the Data API settings. [ADR 0002](docs/adr/0002-supabase-as-postgresql.md) explains why.

NEXUS does not use Supabase Auth or the Supabase client libraries.

## Repository layout

```
backend/src/Nexus.Domain           Entities and business rules. References nothing.
backend/src/Nexus.Application      Use cases, organised by feature.
backend/src/Nexus.Infrastructure   EF Core, caching, background work.
backend/src/Nexus.Api              Controllers, middleware, composition root.
frontend/src/app                   Providers, routes, query client.
frontend/src/features/<name>       api, queries, mutations, schemas, components and pages of one feature.
frontend/src/components            Shared UI and layout.
docs                               Architecture, decisions and roadmap.
scripts                            Local setup, and measuring with many tickets.
```

## Documentation

- [Product requirements](docs/product-requirements.md)
- [Backend architecture](docs/backend-architecture.md): layers, security, concurrency, caching, testing
- [Frontend architecture](docs/frontend-architecture.md): queries, forms, tables, API client
- [Database design and ERD](docs/database.md)
- [API contract](docs/api-contract.md)
- [Performance](docs/performance.md): measurements with 100,000 tickets, and how to repeat them
- [What the dashboard and the reports count](docs/dashboard-metrics.md): the definition of every number
- [Roadmap, risks and spec conflicts](docs/roadmap.md)
- [Architecture decision records](docs/adr)
