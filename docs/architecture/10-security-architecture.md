# 10. Security architecture

Sign-in, tokens and permissions have [their own document](05-authentication-and-authorization.md). This one shows how all protections work together, and where they end.

[← Caching](09-caching-and-performance.md) · Next: [Testing and deployment](11-testing-and-deployment.md)

## Defence in depth

**Defence in depth** means that no single barrier has to be perfect.

```mermaid
flowchart TB
    R["Request from the internet"] --> A["Web server example<br/>HTTPS, HSTS, no frames"]
    A --> B["Same-origin check and strict cookie<br/>on sign-in endpoints"]
    B --> C["Token checked, permissions<br/>come from the server, not the token"]
    C --> D["Rate limits on costly endpoints"]
    D --> E["Permission of the endpoint"]
    E --> F["Validation of every field"]
    F --> G["Visibility filter in the query"]
    G --> H["Constraints in the database"]
    H --> I["Audit log that only grows"]
```

## Threats and answers

| Threat | Answer in the code |
| --- | --- |
| **Stolen access token** | Valid for 10 minutes; can be withdrawn through the `stamp` ([JwtAuthentication.cs](../../backend/src/Nexus.Api/Authorization/JwtAuthentication.cs)) |
| **Stolen refresh token** | Works once; reuse ends the session ([SessionService.cs](../../backend/src/Nexus.Infrastructure/Identity/SessionService.cs)) |
| **Stolen database** | Passwords are PBKDF2 hashes with 210,000 iterations; refresh tokens are stored as hashes |
| **XSS** (a foreign script in the page) | React escapes text; the policy in [content-security-policy.ts](../../frontend/content-security-policy.ts) forbids inline scripts; tokens are not in `localStorage` |
| **CSRF** (another site triggers a request) | `SameSite=Strict`, [RequireSameOriginAttribute.cs](../../backend/src/Nexus.Api/Authorization/RequireSameOriginAttribute.cs); all other endpoints that change data need an `Authorization` header, which a browser never adds by itself |
| **Reading other people's tickets** | `VisibleTo` in every query; the answer is 404 ([TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs)) |
| **Guessing passwords** | 30 attempts per minute and address, plus lockout per account |
| **SQL injection** | LINQ and interpolated SQL that becomes parameters |
| **Getting more rights than allowed** | [AccessGuard.cs](../../backend/src/Nexus.Application/Features/Administration/AccessGuard.cs), [AccessRules.cs](../../backend/src/Nexus.Application/Features/Administration/AccessRules.cs) |
| **Dangerous files** | Contents are checked against the file type, files are stored under random names ([AttachmentInspector.cs](../../backend/src/Nexus.Application/Features/Tickets/AttachmentInspector.cs)) |
| **Formulas in CSV exports** | Values that a spreadsheet would run are made harmless ([Csv.cs](../../backend/src/Nexus.Application/Common/Csv.cs)) |
| **Leaking internals through errors** | Unexpected errors give a general text and a `traceId` ([GlobalExceptionHandler.cs](../../backend/src/Nexus.Api/Middleware/GlobalExceptionHandler.cs)) |

## Component: rate limiting

1. **What is it?** A limit on how often somebody may call an endpoint.
2. **Why does it exist?** Anybody can register, and scripts are faster than people.
3. **What problem does it solve?** Password guessing, floods of tickets, full disks.
4. **Which components does it talk to?** The pipeline, right after authentication.
5. **Which files implement it?** [RateLimiting.cs](../../backend/src/Nexus.Api/Extensions/RateLimiting.cs), and `[EnableRateLimiting]` on the endpoints.
6. **What happens when it runs?** A counter for each person or address decides. When it is used up, the answer is 429 with `Retry-After`.
7. **Analogy.** "Two tickets per customer."
8. **What to learn next.** Fixed window vs token bucket, `X-Forwarded-For`.

| Policy | Limit | Counted per | Used for |
| --- | --- | --- | --- |
| `credentials` | 30 per minute | Network address (IPv6: per /64 network) | Login, registration, change of password |
| `submissions` | 60 per minute | Person | New tickets and comments |
| `uploads` | 30 per minute | Person | Attachments |
| `exports` | 2 at a time | Person | CSV exports |
| `bulk` | 2 at a time | Person | Bulk changes |

Other endpoints have no limit. Behind a proxy, the address is only right if `ReverseProxy:TrustedAddresses` names that proxy ([ServiceCollectionExtensions.cs](../../backend/src/Nexus.Api/Extensions/ServiceCollectionExtensions.cs)). Otherwise everybody shares one address and one limit.

## Component: attachments

1. **What is it?** Upload and download of files for tickets.
2. **Why does it exist?** A screenshot often explains more than a paragraph.
3. **What problem does it solve?** It accepts files from strangers without letting them run or replace anything.
4. **Which components does it talk to?** `IFileStorage` for contents, PostgreSQL for descriptions, the visibility filter.
5. **Which files implement it?** [AttachmentsController.cs](../../backend/src/Nexus.Api/Controllers/AttachmentsController.cs), [AttachmentHandlers.cs](../../backend/src/Nexus.Application/Features/Tickets/AttachmentHandlers.cs), [AttachmentInspector.cs](../../backend/src/Nexus.Application/Features/Tickets/AttachmentInspector.cs), [LocalFileStorage.cs](../../backend/src/Nexus.Infrastructure/Files/LocalFileStorage.cs).
6. **What happens when it runs?** See the diagram.
7. **Analogy.** A coat check: you hand in a coat and get a number, and nobody can guess another one's number.
8. **What to learn next.** Magic bytes, path traversal, object storage.

```mermaid
sequenceDiagram
    participant W as Web app
    participant H as UploadAttachmentHandler
    participant I as AttachmentInspector
    participant S as LocalFileStorage
    participant D as PostgreSQL
    W->>H: file
    H->>D: is the ticket visible?
    H->>I: do name and content fit?
    alt not permitted
        H-->>W: 400
    else ok
        H->>S: save under a random key
        H->>D: attachment and history in one transaction
        alt database fails
            H->>S: delete the file again
        end
        H-->>W: description of the file
    end
```

Limits: 10 MB per file and 50 files per ticket. Downloads check the visibility again.

## Component: the audit log

1. **What is it?** A list of who did what and when: ticket events, sign-outs everywhere, changes to roles, users and settings.
2. **Why does it exist?** After an incident, somebody has to be able to reconstruct it.
3. **What problem does it solve?** The history of a ticket is for its readers; the audit log covers the whole organisation and cannot be changed by the application.
4. **Which components does it talk to?** `AuditTrail` for administrative actions, the outbox for ticket events.
5. **Which files implement it?** [AuditTrail.cs](../../backend/src/Nexus.Application/Features/Audit/AuditTrail.cs), [TicketAuditConsumer.cs](../../backend/src/Nexus.Application/Features/Audit/TicketAuditConsumer.cs), [ListAuditLogHandler.cs](../../backend/src/Nexus.Application/Features/Audit/ListAuditLogHandler.cs), [AuditEntry.cs](../../backend/src/Nexus.Domain/Entities/AuditEntry.cs), trigger in [20261227043410_AddAuditLogAndRetries.cs](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/20261227043410_AddAuditLogAndRetries.cs).
6. **What happens when it runs?** Administrative actions are written in their own transaction. Ticket events arrive some seconds later. The *text* of a description is left out.
7. **Analogy.** A ship's log in ink.
8. **What to learn next.** Append-only data, database triggers, retention rules such as GDPR.

## Headers

| Header | Set by | Purpose |
| --- | --- | --- |
| `Content-Security-Policy` for the API | [SecurityHeadersMiddleware.cs](../../backend/src/Nexus.Api/Middleware/SecurityHeadersMiddleware.cs) | API answers may load nothing |
| `Content-Security-Policy` for the page | [content-security-policy.ts](../../frontend/content-security-policy.ts), only in the build | Only own scripts |
| `frame-ancestors`, `Strict-Transport-Security`, `Permissions-Policy` | [nginx.conf](../../deploy/nginx.conf) | Only if a server like this example is used |
| `X-Content-Type-Options: nosniff`, `Referrer-Policy` | Both | No guessing of types, no leaking of addresses |
| `Cache-Control: no-store` | [SecurityHeadersMiddleware.cs](../../backend/src/Nexus.Api/Middleware/SecurityHeadersMiddleware.cs) | Private answers are not kept |

## Secrets

- Locally, [setup.ps1](../../scripts/setup.ps1) creates random secrets, writes them to `.env` (not in Git) and stores them in .NET *user secrets*. The API itself does not read `.env`.
- On a server, use environment variables such as `ConnectionStrings__Database` and `Auth__SigningKey`.
- The API refuses to start with a signing key that is missing or too short ([AuthOptions.cs](../../backend/src/Nexus.Infrastructure/Identity/AuthOptions.cs)).

## Known gaps

| Gap | Consequence |
| --- | --- |
| **NOT IMPLEMENTED:** virus scan | A permitted type such as PDF can still be harmful |
| **NOT IMPLEMENTED:** email verification | Somebody can register with an address that is not theirs |
| **NOT IMPLEMENTED:** two-factor authentication | A stolen password is enough |
| Sign-ins are in the technical log, not in the audit log | The page "Audit log" cannot answer who signed in when |
| Registration reveals known addresses | It has to say that an address is taken |
| An attacker can keep an account locked | The price of the lockout |
| No rate limit on `/auth/refresh` | Such requests cost one indexed query if the token is unknown |
| `AllowedHosts` is `*` in [appsettings.json](../../backend/src/Nexus.Api/appsettings.json) | The server in front has to check the host name |
| Styles may be inline in the page policy | A deliberate exception for dialogs |

**UNKNOWN:** whether an independent security review or penetration test has taken place. The repository has none.
