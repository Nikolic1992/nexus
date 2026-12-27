# NEXUS

[![CI](https://github.com/Nikolic1992/nexus/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Nikolic1992/nexus/actions/workflows/ci.yml)

**One workspace. Every request. Complete visibility.**

NEXUS is a service desk for the whole company. People ask IT, HR, Finance, Operations or Customer Support for something, and each department works through its requests in one place, with deadlines, reports and a record of who did what.

![The overview of an administrator: figures of the last 30 days, and tickets created and resolved per day](docs/images/overview.png)

| A ticket, with replies, internal notes and countdowns | The same application on a phone, in the dark theme |
| --- | --- |
| <img src="docs/images/ticket.png" width="640" alt="A ticket with its conversation on the left and its details on the right"> | <img src="docs/images/phone.png" width="190" alt="A list of tickets on a narrow screen"> |

The pictures show the demonstration data that you get by following the steps below.

## What it does

- **Tickets** from the request to the solution: replies, internal notes, files, assignment, related tickets, and a complete history. If two people change one ticket, nobody's work is overwritten silently.
- **Lists** that sort, filter and search on the server, with columns to arrange, views to save, changes to many tickets at once, and CSV export.
- **Deadlines** for the first response and the resolution, counted in business hours and around holidays, with escalation and rules such as "critical IT tickets go to the escalation team".
- **Overview and reports**, where every number opens the tickets behind it.
- **Knowledge base**, which suggests articles to people while they write a ticket.
- **Notifications**, and an **audit log** whose entries the application cannot change.
- **Five roles**, from requesters who see only their own tickets to administrators. What somebody cannot see looks as if it did not exist.
- Light and dark theme, from phone to desktop, with keyboard navigation.

### What it does not do

- **There is no email.** Notifications appear in the application only. A forgotten password cannot be reset, not even by an administrator, and email addresses are not verified.
- **Administrators cannot create accounts.** People register themselves as requesters, and an administrator then gives them another role.
- **Files are not scanned for viruses.** Only common document and picture formats are accepted.
- One installation serves one organisation, in English.

The [roadmap](docs/roadmap.md) lists all known limits, with the reason for each.

## Run it locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Node.js](https://nodejs.org) 22.22.2 or later. For PostgreSQL and Redis you need Docker, except on Windows, where a script can run both without it. The first time, the steps download several hundred megabytes.

These are the steps for Windows. Run them in the folder of the repository. For macOS and Linux, [see below](#macos-and-linux).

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

Then open http://localhost:5174 and sign in as `admin@nexus.example`. The password is the value of `DEMO_PASSWORD` in the file `.env`, which step 1 created.

| Address | What it is |
| --- | --- |
| http://localhost:5174 | Web app |
| http://localhost:5080/swagger | API documentation (Development only) |
| http://localhost:5080/health/ready | Readiness probe: 503 when the database is unreachable |
| http://localhost:5080/health/live | Liveness probe: the process is running |

`infra.ps1` downloads the official portable PostgreSQL (about 330 MB, once) and runs [Microsoft Garnet](https://microsoft.github.io/garnet/) as the Redis-compatible cache. Both live in `%LOCALAPPDATA%\nexus-dev` and listen on loopback only. Stop them with `scripts/infra.ps1 stop`.

### The demonstration accounts

`--seed` creates one account per role. They share one password, `DEMO_PASSWORD` in your `.env`. It is generated on your machine and never committed.

| Email | Role |
| --- | --- |
| `superadmin@nexus.example` | SuperAdmin |
| `admin@nexus.example` | Admin |
| `manager@nexus.example` | Manager |
| `agent@nexus.example` | Agent |
| `requester@nexus.example` | Requester |

The agent and the manager work in IT Support; the administrators see every department. `--seed` also adds a few colleagues, about 30 example tickets and nine help articles, once. Office hours, two SLA policies and one workflow rule are added while there are none: critical IT tickets go to the IT Escalation team. It never adds demonstration data without a demo password.

You can also register, which creates a Requester. An administrator can then give the account another role under **Administration → Users**. Safari refuses the sign-in cookie on `http://localhost`; use Chrome, Edge or Firefox for local development.

### After updating the code

Stop the API and the web app, then repeat steps 1, 3 and 4. Setup keeps existing values in `.env` and adds new ones.

### If a port is taken

| Port | How to use another one |
| --- | --- |
| 5432 or 6379, database and cache | Change `POSTGRES_PORT` or `REDIS_PORT` in `.env`, then repeat steps 1 and 2 |
| 5080, API | `dotnet run --project backend/src/Nexus.Api -- --urls http://localhost:5090`, and set the environment variable `NEXUS_API_URL` to that address before you start the web app |
| 5174, web app | `npm run dev --prefix frontend -- --port 5184` |

### macOS and Linux

Copy `.env.example` to `.env`, replace the three placeholders, and run `docker compose up -d`. Then:

```bash
cd backend/src/Nexus.Api
dotnet user-secrets set "ConnectionStrings:Database" "Host=127.0.0.1;Port=5432;Database=nexus;Username=nexus;Password=<from .env>"
dotnet user-secrets set "ConnectionStrings:Redis" "127.0.0.1:6379"
dotnet user-secrets set "Auth:SigningKey" "$(openssl rand -base64 32)"
dotnet user-secrets set "Seed:DemoPassword" "<DEMO_PASSWORD from .env, at least 12 characters>"
cd ../../..
dotnet tool restore
npm ci --prefix frontend
```

Go on with steps 3 and 4 above.

## Everyday commands

| Task | Command |
| --- | --- |
| Backend build | `dotnet build backend/Nexus.sln` (stop the API first, because Windows locks the files of a running program) |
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

Set `NEXUS_API_URL` to point the Vite proxy at an API other than `http://localhost:5080`.

## Hosting

```powershell
dotnet publish backend/src/Nexus.Api -c Release -o publish/api
npm run build --prefix frontend                                    # writes frontend/dist
```

1. Set the variables above for the API. Run `dotnet Nexus.Api.dll --migrate --seed` in its folder once, and `--migrate` again with every new version. Then run `dotnet Nexus.Api.dll`.
2. Serve `frontend/dist` and `/api` over HTTPS **on one host name**. Sign-in depends on it. [`deploy/nginx.conf`](deploy/nginx.conf) is a commented example with the security headers that the web server has to send. It has not been run on a real server yet, so test it before you rely on it.
3. Have the proxy pass on the original `Host` header, and name the proxy in `ReverseProxy__TrustedAddresses__0`.
4. Back up the database and the folder for attachments together.

### Using Supabase

1. Create a project and open **Connect**. Use the **session pooler** string (port 5432). The transaction pooler (port 6543) breaks prepared statements and session state.
2. Download the CA certificate from the database settings, and connect with `SSL Mode=VerifyFull;Root Certificate=<path>`.
3. Set `ConnectionStrings__Database`, `Auth__SigningKey`, `FileStorage__RootPath` and the two `Seed__Admin…` variables, then run the API once with `--migrate --seed`.
4. Leave the `nexus` schema out of **Exposed schemas** in the Data API settings. [ADR 0002](docs/adr/0002-supabase-as-postgresql.md) explains why.

NEXUS does not use Supabase Auth or the Supabase client libraries.

## Stack

| Layer | Technology |
| --- | --- |
| Web | React 19, TypeScript (strict), Vite, Tailwind CSS 4, shadcn/ui, TanStack Query, Table and Form, Zod |
| API | .NET 10, ASP.NET Core controllers, EF Core 10, Serilog, OpenAPI |
| Data | PostgreSQL 17 (Supabase when hosted), Redis |
| Tests | xUnit v3 against real PostgreSQL and Redis; Vitest and React Testing Library |

[GitHub Actions](.github/workflows/ci.yml) builds, checks and tests every push to `main` and every pull request.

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
deploy                             An example of a web server configuration.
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
