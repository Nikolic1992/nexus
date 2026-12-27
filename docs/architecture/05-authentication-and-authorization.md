# 05. Authentication and authorization

Two words that are easy to confuse:

- **Authentication**: *who are you?* Sign-in, tokens, cookies.
- **Authorization**: *what may you do?* Permissions, departments, visibility.

[← Database](04-database-erd.md) · Next: [Request lifecycle](06-api-request-lifecycle.md)

## The two credentials

| | Access token | Refresh token |
| --- | --- | --- |
| What it is | A signed **JWT** (JSON Web Token) | 32 random bytes |
| Lives for | 10 minutes | 7 days without use, 30 days at most |
| Where in the browser | A JavaScript variable ([authentication.ts](../../frontend/src/lib/api/authentication.ts)) | An `HttpOnly` cookie that scripts cannot read |
| On the server | Not stored | Only its SHA-256 hash, in `refresh_tokens` |
| Sent with | Every API request, in the `Authorization` header | Only requests under `/api/v1/auth` |

The times are defaults in [AuthOptions.cs](../../backend/src/Nexus.Infrastructure/Identity/AuthOptions.cs) and can be configured.

**Why two?** A token that is sent everywhere should be short-lived, in case it leaks. But nobody wants to type a password every ten minutes. The long-lived token is therefore locked away and only used to get a new short one.

## Component: sign-in

1. **What is it?** The exchange of an email address and password for the two credentials.
2. **Why does it exist?** The server must know who is asking before it shows anything.
3. **What problem does it solve?** It proves identity without telling attackers which accounts exist.
4. **Which components does it talk to?** ASP.NET Core Identity (password hashing), PostgreSQL, `SessionService`.
5. **Which files implement it?** [AuthController.cs](../../backend/src/Nexus.Api/Controllers/AuthController.cs), [LoginHandler.cs](../../backend/src/Nexus.Application/Features/Auth/LoginHandler.cs), [PasswordVerifier.cs](../../backend/src/Nexus.Application/Features/Auth/PasswordVerifier.cs), [SessionService.cs](../../backend/src/Nexus.Infrastructure/Identity/SessionService.cs), [AccessTokenIssuer.cs](../../backend/src/Nexus.Infrastructure/Identity/AccessTokenIssuer.cs).
6. **What happens when it runs?** See the diagram.
7. **Analogy.** The hotel reception checks your passport once and gives you a room key.
8. **What to learn next.** Password hashing (PBKDF2), timing attacks, account lockout.

```mermaid
sequenceDiagram
    actor U as Person
    participant W as Web app
    participant C as AuthController
    participant H as LoginHandler
    participant P as PasswordVerifier
    participant S as SessionService
    participant D as PostgreSQL
    U->>W: email and password
    W->>C: POST /api/v1/auth/login
    C->>H: HandleAsync
    H->>D: find user by email
    H->>P: VerifyAsync
    alt unknown, locked or wrong password
        P-->>H: false
        H-->>C: null
        C-->>W: 401 auth.invalid_credentials
    else correct
        P-->>H: true
        H->>S: StartAsync
        S->>D: lock user row, insert refresh token hash
        S->>D: read roles and permissions
        S-->>C: AuthSession
        C-->>W: access token and user as JSON, refresh token as cookie
        W->>W: acceptSession keeps the token in memory
    end
```

Details worth knowing:

- All failures give the same answer. For an unknown or locked account the server still computes a hash, so the answer takes about as long.
- After 5 failures an account is locked for 5 minutes. `RecordFailureAsync` counts in one SQL statement, so parallel guesses are all counted.
- `StartAsync` checks the account again under a lock, because it could have changed since the password was verified.

## Component: the JWT access token

1. **What is it?** Text with three parts: header, claims, signature. Anyone can *read* it, but only the server can *make* a valid one.
2. **Why does it exist?** The server can recognise the caller without a session table.
3. **What problem does it solve?** Each API instance can check it alone.
4. **Which components does it talk to?** `JwtAuthentication` checks it, `UserAccessReader` supplies the permissions.
5. **Which files implement it?** [AccessTokenIssuer.cs](../../backend/src/Nexus.Infrastructure/Identity/AccessTokenIssuer.cs), [JwtAuthentication.cs](../../backend/src/Nexus.Api/Authorization/JwtAuthentication.cs), [UserAccessReader.cs](../../backend/src/Nexus.Infrastructure/Identity/UserAccessReader.cs).
6. **What happens when it runs?** See the diagram. The token holds the user's id (`sub`), a token id (`jti`) and a `stamp`, and **no roles or permissions**.
7. **Analogy.** A signed wristband at a festival. The guard checks the signature, then looks at today's guest list for what you may do.
8. **What to learn next.** JWT claims, HMAC signatures, why a JWT is not encrypted.

```mermaid
sequenceDiagram
    participant W as Web app
    participant J as JwtBearer
    participant A as AddCurrentAccessAsync
    participant R as UserAccessReader
    participant K as Redis
    participant D as PostgreSQL
    W->>J: request with Bearer token
    J->>J: check signature, issuer, audience, lifetime
    J->>A: OnTokenValidated
    A->>R: GetAsync
    R->>K: perm entry of this user
    alt not in the cache
        R->>D: active user, roles, permissions
        R->>K: keep for 60 seconds
    end
    R-->>A: stamp, roles, permissions
    opt stamp differs from the token
        A->>R: GetFreshAsync asks the database
    end
    alt inactive, or stamp still differs
        A-->>W: 401
    else ok
        A->>A: build a new principal from database values
    end
```

**What the `stamp` is for.** Each user has a security stamp that changes with the password or with "sign out everywhere". The token carries a hash of it. When the stamps differ, the token is refused, although it has not expired. This gives an otherwise self-contained token a way to be withdrawn.

## Component: refresh token rotation

1. **What is it?** *Rotation* means that each refresh token works **once**. Using it returns a new one.
2. **Why does it exist?** If a thief copies a token, sooner or later both the thief and the owner use the same one. That is a visible sign of theft.
3. **What problem does it solve?** With tokens that work many times, a theft could go unnoticed for weeks.
4. **Which components does it talk to?** The browser through the cookie, `refresh_tokens`, and the user's row as a lock.
5. **Which files implement it?** [SessionService.cs](../../backend/src/Nexus.Infrastructure/Identity/SessionService.cs) (`RefreshAsync`), [RefreshToken.cs](../../backend/src/Nexus.Domain/Entities/RefreshToken.cs), in the browser [session-refresh.ts](../../frontend/src/features/auth/session-refresh.ts).
6. **What happens when it runs?** See the diagrams. All tokens of one sign-in share a `family_id`. When a used token comes back, the whole family is revoked.
7. **Analogy.** A cloakroom ticket that is swapped for a new one at each visit. If somebody shows an old ticket, the attendant locks the locker.
8. **What to learn next.** Replay attacks, `SELECT ... FOR UPDATE`, OAuth refresh token rotation.

```mermaid
sequenceDiagram
    participant T as This tab
    participant L as Browser lock
    participant C as AuthController
    participant S as SessionService
    participant D as PostgreSQL
    T->>L: exclusively, one tab at a time
    L-->>T: my turn
    T->>C: POST /auth/refresh with cookie
    C->>S: RefreshAsync
    S->>D: find owner by token hash
    S->>D: lock user row, then read token
    alt token is usable
        S->>D: mark as used, insert replacement
        S-->>C: new session
        C-->>T: 200, new access token, new cookie
    else used up to 10 seconds ago, replacement untouched
        S->>D: revoke lost replacement, insert another
        S-->>C: new session
        C-->>T: 200
    else used or revoked before
        S->>D: revoke the whole family
        C-->>T: 401 auth.session_ended, cookie deleted
    else only expired
        C-->>T: 401 auth.session_ended, cookie deleted
    end
```

The second case is the *lost response*: somebody reloads the page while a refresh is running, so the browser never receives the new cookie. Without the grace period, an ordinary reload would look like theft.

```mermaid
stateDiagram-v2
    [*] --> Usable: StartFamily or Rotate
    Usable --> Used: exchanged for a new one
    Usable --> Expired: idle time or family time is over
    Usable --> Revoked: sign-out, password change, or theft noticed
    Used --> Used: lost response
    Used --> Revoked
    Expired --> [*]: CleanupJob after the family has expired
    Used --> [*]: CleanupJob after the family has expired
    Revoked --> [*]: CleanupJob after the family has expired
```

"Lost response" means the 10 seconds of grace described above. These states are not a column. They follow from `used_at`, `revoked_at` and `expires_at`. Used tokens stay in the table until the family has expired, because recognising a replay needs them.

## The cookie, attribute by attribute

`RefreshCookie` in [AuthController.cs](../../backend/src/Nexus.Api/Controllers/AuthController.cs):

| Attribute | Protects against |
| --- | --- |
| `HttpOnly` | Scripts reading the token |
| `Secure` | Sending it over an unencrypted connection |
| `SameSite=Strict` | Other sites causing requests that carry it (**CSRF**) |
| `Path=/api/v1/auth` | Sending it with requests that do not need it |

As a second barrier, [RequireSameOriginAttribute.cs](../../backend/src/Nexus.Api/Authorization/RequireSameOriginAttribute.cs) refuses requests to the authentication endpoints that the browser marks as coming from another origin.

## Component: authorization by permission

1. **What is it?** A rule on an endpoint: "needs `reports.read`".
2. **Why does it exist?** Not everybody who is signed in may do everything.
3. **What problem does it solve?** Code asks for *permissions*, not roles, so an administrator can change what a role may do without a new release.
4. **Which components does it talk to?** The principal built by `AddCurrentAccessAsync`.
5. **Which files implement it?** [HasPermissionAttribute.cs](../../backend/src/Nexus.Api/Authorization/HasPermissionAttribute.cs), [Permissions.cs](../../backend/src/Nexus.Application/Identity/Permissions.cs) (15 permissions), [Roles.cs](../../backend/src/Nexus.Application/Identity/Roles.cs) (5 roles).
6. **What happens when it runs?** The attribute itself supplies a claims requirement. If the permission claim is missing, the answer is 403. No named policies are registered.
7. **Analogy.** Your badge opens certain doors.
8. **What to learn next.** Role-based access control, ASP.NET Core authorization requirements.

| Role | Default permissions (from [Roles.cs](../../backend/src/Nexus.Application/Identity/Roles.cs)) |
| --- | --- |
| Requester | Read, create and reopen tickets |
| Agent | In addition: update, assign and close tickets, manage articles |
| Manager | In addition: read reports |
| Admin | Everything except `settings.manage` |
| SuperAdmin | Everything |

`settings.manage` includes changing what roles may do ([RolesController.cs](../../backend/src/Nexus.Api/Controllers/RolesController.cs)). Without an attribute, an endpoint still needs a signed-in user, because of `MapControllers().RequireAuthorization()`.

## Component: resource-level authorization

1. **What is it?** A decision about *this one ticket*, not about tickets in general.
2. **Why does it exist?** An IT agent has `tickets.update`, but must not change tickets of HR.
3. **What problem does it solve?** The most common serious mistake in web APIs: changing the id in the address and seeing somebody else's data.
4. **Which components does it talk to?** Every ticket handler; dashboards, notifications and attachments use the same filter.
5. **Which files implement it?** [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs): `TicketViewerReader`, `TicketViewer`, `TicketVisibility`.
6. **What happens when it runs?** Three questions, in this order:

```mermaid
flowchart TB
    A["Request for one ticket"] --> B{"Endpoint permission?<br/>HasPermission"}
    B -->|no| F1["403"]
    B -->|yes| C{"In the visible set?<br/>VisibleTo"}
    C -->|no| F2["404, as if it did not exist"]
    C -->|yes| D{"Permission in this department?<br/>Demand or MayMoveTo"}
    D -->|no| F3["403 with an explanation"]
    D -->|yes| E["Continue"]
```

7. **Analogy.** Your badge opens the archive (permission). Inside, you see only the cabinets of your department (visibility), and only on some folders you may write (demand).
8. **What to learn next.** "Broken object level authorization" in the OWASP API Top 10.

| Who | Sees which tickets |
| --- | --- |
| Admin, SuperAdmin | All of the organisation |
| Agent, Manager | Those of departments in which they belong to an active team, and their own requests |
| Requester | Their own requests |

Internal notes are removed *in the database query* for everybody who does not work in the ticket's department (the second `VisibleTo`, for `ITicketContent`).

**Administration has its own guard.** [AccessGuard.cs](../../backend/src/Nexus.Application/Features/Administration/AccessGuard.cs) makes sure that nobody can give more access than they have themselves, and that one SuperAdmin always remains.

## The classes together

```mermaid
classDiagram
    class AuthController {
        +Login()
        +Refresh()
        +Logout()
        +ChangePassword()
    }
    class LoginHandler {
        +HandleAsync(request)
    }
    class PasswordVerifier {
        +VerifyAsync(user, password)
    }
    class ISessionService {
        <<interface>>
        +StartAsync(userId, securityStamp)
        +RefreshAsync(refreshToken)
        +RevokeAsync(refreshToken)
        +RevokeAllAsync(userId)
    }
    class SessionService
    class AccessTokenIssuer {
        +Issue(userId, stamp)
    }
    class IUserAccessReader {
        <<interface>>
        +GetAsync(userId)
        +GetFreshAsync(userId)
        +ForgetAsync(userIds)
    }
    class UserAccessReader
    class RefreshToken {
        +StartFamily()
        +IsUsable(now)
        +IsLostResponse()
        +Rotate()
        +Revoke(now)
    }
    AuthController --> ISessionService
    AuthController ..> LoginHandler
    LoginHandler --> PasswordVerifier
    LoginHandler --> ISessionService
    ISessionService <|.. SessionService
    SessionService --> AccessTokenIssuer
    SessionService --> IUserAccessReader
    SessionService ..> RefreshToken
    IUserAccessReader <|.. UserAccessReader
```

## NOT IMPLEMENTED

- Email verification and "forgot password". Both need email, which NEXUS cannot send.
- Creating accounts as an administrator, single sign-on, two-factor authentication.
- Several signing keys at once. A new `Auth:SigningKey` makes all access tokens invalid. Refresh tokens do not depend on it, so clients then simply refresh.
- A rate limit on `/auth/refresh`. Login, registration and password change have one ([RateLimiting.cs](../../backend/src/Nexus.Api/Extensions/RateLimiting.cs)).
