# 0004. Access token in memory, refresh token in a cookie, one origin

**Status:** accepted and implemented, December 2026. The grace period and the `Sec-Fetch-Site` check were added during implementation, the content security policy in Phase 9.

## Context

Anything in `localStorage` can be stolen by a single cross-site scripting bug. Cookies are sent automatically, which invites cross-site request forgery.

## Decision

- **Access token:** a JWT valid for 10 minutes, held in a JavaScript variable and sent as a `Bearer` header.
- **Refresh token:** 256 random bits in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie with path `/api/v1/auth`. Only its SHA-256 hash is stored.
- **Rotation:** each use issues a new token in the same family. Presenting a used token revokes the family.
- **Grace period:** for 10 seconds, a used token may be presented again if nobody has used its replacement. The replacement is revoked and another one is issued.
- **Lifetime:** a session ends after 7 days without use, and after 30 days in any case.
- **Security stamp:** the access token carries a hash of the user's security stamp. Changing the password or signing out everywhere changes the stamp, and older access tokens stop working at once.
- **One origin:** the web app and API share a host in every environment, using Vite's proxy in development and a reverse proxy in production. CORS stays disabled.

## Why

Scripts cannot read the refresh token, and business endpoints ignore cookies, so forgery has nothing to act on there. The authentication endpoints also refuse requests that another site made the browser send. They check `Sec-Fetch-Site`, or `Origin` when that header is missing. This covers sibling subdomains, which `SameSite` trusts. A plain SHA-256 hash is enough, because the token is already random; slow password hashing protects guessable secrets.

**Why a grace period?** Strict rotation signs people out for reloading a page. The server replaces the token, the browser drops the response, and the next page load presents the old token. In a browser test with three lost responses, the session survived with the grace period and ended without it. Theft is still detected: a thief who uses the token within those 10 seconds revokes the owner's replacement, and the owner's next refresh then ends the session for both.

## Consequences

- Reloading the page loses the access token, so the app starts with a silent refresh.
- Cross-site scripting can still act as the user while the page is open. A content security policy therefore keeps foreign and inline scripts from running at all. It is written into the built page, so it does not depend on how the site is hosted. Only `frame-ancestors` needs a header from the web server.
- Two tabs refreshing together would look like token theft. The frontend serialises refreshes with the Web Locks API.
- A JWT cannot be recalled. Permissions are therefore read on the server for each request and are not stored in the token. An ordinary sign-out revokes the refresh token only, so a copied access token would keep working for up to 10 minutes.
