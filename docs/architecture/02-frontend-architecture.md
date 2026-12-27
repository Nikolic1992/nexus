# 02. Frontend architecture

The web app is a *single-page application* (SPA): the browser loads one HTML page, and JavaScript draws every screen. It is built with React 19, TypeScript and Vite ([package.json](../../frontend/package.json)).

[← High-level architecture](01-high-level-architecture.md) · Next: [Backend](03-backend-architecture.md)

## Map of the folders

| Folder | Contains |
| --- | --- |
| [app/](../../frontend/src/app/) | The composition: providers, query client, routes, error screens |
| [features/](../../frontend/src/features/) | One folder per business area: tickets, auth, dashboard, sla, knowledge and others |
| [components/](../../frontend/src/components/) | Shared UI without business knowledge: buttons, tables, forms, layout |
| [lib/](../../frontend/src/lib/) | Technical helpers, above all the API client |
| [test/](../../frontend/src/test/) | Helpers for tests |

Inside a feature the names repeat: `api` (HTTP calls), `queries` (reading), `mutations` (changing), `schemas` (Zod), `components`, `pages`. Small features leave out what they do not need.

```mermaid
flowchart TB
    Main["main.tsx"] --> Prov["Providers<br/>query client, tooltips"]
    Main --> Routes["createRoutes"]
    Routes --> Pages["Feature pages"]
    Pages --> Q["queries and mutations"]
    Pages --> UI["Shared components"]
    Q --> FApi["Feature api files"]
    FApi --> Client["lib/api client"]
    Client -->|"fetch /api/v1"| Backend["ASP.NET Core API"]
    Auth["features/auth/session.ts"] -.->|"gives hooks to"| Client
```

## Component: entry point and providers

1. **What is it?** The first code that runs in the browser.
2. **Why does it exist?** Something has to create the shared objects once and connect them.
3. **What problem does it solve?** No component has to create its own cache or router, so all screens share the same data.
4. **Which components does it talk to?** TanStack Query, React Router and the session module.
5. **Which files implement it?** [main.tsx](../../frontend/src/main.tsx), [providers.tsx](../../frontend/src/app/providers.tsx), [query-client.ts](../../frontend/src/app/query-client.ts).
6. **What happens when it runs?** `createQueryClient()` makes the cache, `connectSession(queryClient)` connects sign-in to the API client, `createRoutes(queryClient)` makes the routes, and React renders `Providers` around `RouterProvider`.
7. **Analogy.** Switching on the electricity and water before anybody enters a building.
8. **What to learn next.** React components and context, `createRoot`, ES modules.

## Component: routing

1. **What is it?** React Router 8 in "data router" mode. It decides which page belongs to an address.
2. **Why does it exist?** The browser loads only one HTML page, so the app itself must react to the address.
3. **What problem does it solve?** Links, the back button and bookmarks work. Pages are downloaded only when needed (`lazy`).
4. **Which components does it talk to?** The session (guards), TanStack Query (early loading) and the page components.
5. **Which files implement it?** [routes.tsx](../../frontend/src/app/routes.tsx), [route-guards.ts](../../frontend/src/features/auth/route-guards.ts), [require-permission.tsx](../../frontend/src/features/auth/components/require-permission.tsx), [signed-in-area.tsx](../../frontend/src/features/auth/components/signed-in-area.tsx), [route-error.tsx](../../frontend/src/app/route-error.tsx).
6. **What happens when it runs?** See the diagram below.
7. **Analogy.** A receptionist who first checks your badge, then shows you the right room, and phones ahead so that the room is prepared.
8. **What to learn next.** React Router loaders, route middleware, code splitting.

```mermaid
flowchart TB
    Url["Address changes"] --> Guard{"requireUser:<br/>is there a session?"}
    Guard -->|no| SignIn["Redirect to /sign-in?next=..."]
    Guard -->|yes| Load["Loader starts requests early<br/>preload"]
    Load --> Lazy["Page code is downloaded<br/>lazy import"]
    Lazy --> Perm{"RequirePermission<br/>on some routes"}
    Perm -->|missing| NoAccess["No access page"]
    Perm -->|ok| Page["Page reads the same query"]
```

The `preload` helper starts requests but does not wait for them and ignores their errors, because the page observes the same query and shows loading and failure itself. The guards protect *nothing* by themselves: the comment in [route-guards.ts](../../frontend/src/features/auth/route-guards.ts) says so, and the API checks every request again.

## Component: the API client

1. **What is it?** Two functions, `apiRequest` and `apiDownload`. Only the private function `exchange` behind them, with its helper `send`, reaches `fetch`.
2. **Why does it exist?** Tokens, errors and response checks should be written once.
3. **What problem does it solve?** Every feature gets the same behaviour: a bearer token, one automatic retry after a 401, typed errors and a validated response.
4. **Which components does it talk to?** The feature `api` files call it. It calls the backend, and the session hooks when a token was refused.
5. **Which files implement it?** [client.ts](../../frontend/src/lib/api/client.ts), [authentication.ts](../../frontend/src/lib/api/authentication.ts), [errors.ts](../../frontend/src/lib/api/errors.ts), [retry.ts](../../frontend/src/lib/api/retry.ts).
6. **What happens when it runs?** It adds the query string, headers and `Idempotency-Key`, sends the request, renews the token once after a 401, turns a failure into an error class and checks the body with a Zod schema.
7. **Analogy.** The post room of an office: everybody hands in letters, and one team knows about stamps, addresses and returned mail.
8. **What to learn next.** `fetch`, HTTP status codes, `AbortSignal`.

```mermaid
sequenceDiagram
    participant Q as Query function
    participant C as apiRequest
    participant A as API
    participant S as refreshSession
    Q->>C: path, schema, options
    C->>A: request with access token
    alt 401 Unauthorized
        A-->>C: 401
        C->>S: replaceAccessToken
        S->>A: POST /auth/refresh with cookie
        A-->>S: new access token
        C->>A: the same request once more
    end
    A-->>C: JSON
    C->>C: schema.safeParse
    C-->>Q: typed data, or a thrown error
```

If the second answer is a 401 as well, `reportSessionEnded` ends the session. There is no third attempt, so it cannot loop. If another request has already renewed the token, `replaceAccessToken` returns that token without a new refresh.

### The three error classes

| Class | Meaning | Retried for reads by `shouldRetry`? |
| --- | --- | --- |
| `ApiError` | The server answered with a failure status; carries `status`, `code`, `traceId`, `fieldErrors` | Only for 5xx and 429 |
| `NetworkError` | No answer arrived | Yes |
| `ContractError` | The answer does not fit the Zod schema | No |

`describeError` turns each into wording for people. [error-state.tsx](../../frontend/src/components/error-state.tsx) shows it on pages, [form-error.tsx](../../frontend/src/components/form/form-error.tsx) in forms, and [route-error.tsx](../../frontend/src/app/route-error.tsx) when a whole page fails. Reads are retried at most twice. Changes are not retried unless a mutation asks for it.

## Component: TanStack Query and `queryOptions`

1. **What is it?** A cache for *server state*: data that belongs to the server and that the browser only has a copy of.
2. **Why does it exist?** Without it, every component would manage loading, errors, repeated requests and old data itself.
3. **What problem does it solve?** Two components that need the same ticket share one request and one copy.
4. **Which components does it talk to?** Pages use it through `useQuery` and `useMutation`; it calls the feature `api` files.
5. **Which files implement it?** [query-client.ts](../../frontend/src/app/query-client.ts); for tickets [ticket.keys.ts](../../frontend/src/features/tickets/queries/ticket.keys.ts), [ticket.options.ts](../../frontend/src/features/tickets/queries/ticket.options.ts) and [ticket.mutations.ts](../../frontend/src/features/tickets/mutations/ticket.mutations.ts).
6. **What happens when it runs?** A query has a *key*. If fresh data exists for the key, it is shown at once. Otherwise the query function runs. After a change, keys are *invalidated*, and visible queries load again.
7. **Analogy.** A notice board with dated copies. You read the copy, and when it is old or crossed out, somebody fetches a new one.
8. **What to learn next.** Query keys, `staleTime` vs `gcTime`, invalidation, optimistic updates.

**Why factories?** `ticketQueries.detail(id)` returns the key, the function and the freshness together, through `queryOptions`. The route loader and the page use the same factory, so they cannot disagree about the key.

```mermaid
flowchart LR
    All["tickets"] --> Lists["list"]
    All --> Views["saved-views"]
    All --> Details["detail"]
    Lists --> L1["one list per filter"]
    Lists --> L2["count, search, queues"]
    Details --> D1["one ticket id"]
    D1 --> T["ticket"]
    D1 --> Co["comments"]
    D1 --> H["history"]
```

Keys are hierarchical. Invalidating `ticketKeys.lists()` therefore refreshes lists, counters, search and queues, but not saved views.

| Setting | Value | Source |
| --- | --- | --- |
| Default `staleTime` | 30 seconds | [query-client.ts](../../frontend/src/app/query-client.ts) |
| Default `gcTime` | 5 minutes | [query-client.ts](../../frontend/src/app/query-client.ts) |
| One ticket, its comments and history | 5 seconds | `JUST_LOADED` in [ticket.options.ts](../../frontend/src/features/tickets/queries/ticket.options.ts) |
| Unread notifications | asked every 60 seconds | [notification.options.ts](../../frontend/src/features/notifications/queries/notification.options.ts) |
| System status page | asked every 30 seconds | [system.options.ts](../../frontend/src/features/system/queries/system.options.ts) |

**What mutations do to the cache.** Most ticket commands put the server's answer into the cache (`acceptTicket`) and invalidate history and lists. Creating a ticket only invalidates. Watching a ticket is the one *optimistic* update: it shows the result before the server answers and undoes it on failure (`watchTicketOptions`).

## Component: forms with TanStack Form and Zod

1. **What is it?** TanStack Form keeps the values and errors of a form. Zod describes what valid data looks like and checks it at run time.
2. **Why does it exist?** TypeScript types disappear when the code is built. Zod still works while the program runs.
3. **What problem does it solve?** People see mistakes immediately, next to the right input, and server messages appear in the same place.
4. **Which components does it talk to?** Pages use `useAppForm`; submitting calls a mutation.
5. **Which files implement it?** [app-form.ts](../../frontend/src/components/form/app-form.ts), [text-field.tsx](../../frontend/src/components/form/text-field.tsx), [use-field.tsx](../../frontend/src/components/form/use-field.tsx), [submit-button.tsx](../../frontend/src/components/form/submit-button.tsx), [leave-guard.tsx](../../frontend/src/components/form/leave-guard.tsx); a schema example is [ticket-form.schemas.ts](../../frontend/src/features/tickets/schemas/ticket-form.schemas.ts).
6. **What happens when it runs?** On submit the schema checks the values. If they pass, the mutation runs. If the server refuses, `serverErrors` maps its `errors` to the fields.
7. **Analogy.** A clerk who checks the paper form at the desk before it goes to the office, where it is checked again.
8. **What to learn next.** Controlled inputs, `z.object`, `z.infer`, accessible error messages.

Zod is used in two places: for forms, and for every API response in `apiRequest`. All code imports `z` from [zod.ts](../../frontend/src/lib/zod.ts), which sets `jitless: true`, because Zod's faster mode needs a feature that the content security policy forbids.

The limits in the frontend schemas repeat those of the backend by hand. No code is generated from the OpenAPI document, so a changed limit has to be changed in both places.

## Component: authentication state

1. **What is it?** The knowledge of who is signed in: a short-lived access token in a JavaScript variable, and a `session` entry in the query cache.
2. **Why does it exist?** Every request needs the token, and many components need the user's permissions.
3. **What problem does it solve?** The token is never written to `localStorage`, where an injected script could find it later.
4. **Which components does it talk to?** The API client, the router guards, and other browser tabs.
5. **Which files implement it?** [session.ts](../../frontend/src/features/auth/session.ts), [session-refresh.ts](../../frontend/src/features/auth/session-refresh.ts), [current-user.ts](../../frontend/src/features/auth/current-user.ts), [auth.options.ts](../../frontend/src/features/auth/queries/auth.options.ts).
6. **What happens when it runs?** After a page load there is no token. `sessionOptions` calls `refreshSession`, which exchanges the HttpOnly cookie for a new token. `useCurrentUser` gives the user to components.
7. **Analogy.** A day ticket in your hand (access token) and a membership card in the safe of the club (cookie). You lose the day ticket when you leave, and get a new one with the card.
8. **What to learn next.** Cookies vs memory vs `localStorage`, cross-site scripting (XSS), the Web Locks API.

Two details for several tabs:

- **Refreshing.** Each refresh cookie works once. `exclusively` uses a browser lock so that tabs take turns.
- **Signing out.** `announceSignOut` tells the other tabs through a `BroadcastChannel`.

When another person signs in, `acceptSession` removes all cached server data first. The full flow is in [Authentication](05-authentication-and-authorization.md).

## Component: shared UI

1. **What is it?** Reusable building blocks without business rules.
2. **Why does it exist?** The same button, dialog or table should look and behave alike everywhere.
3. **What problem does it solve?** Accessibility and behaviour are solved once.
4. **Which components does it talk to?** Only with its props; features use it.
5. **Which files implement it?** [ui/](../../frontend/src/components/ui/) (buttons, dialogs, built on Radix UI), [data-table/](../../frontend/src/components/data-table/) (TanStack Table), [form/](../../frontend/src/components/form/), [layout/](../../frontend/src/components/layout/), [managed/](../../frontend/src/components/managed/) (administration lists and editors).
6. **What happens when it runs?** For example [use-versioned-save.ts](../../frontend/src/components/managed/use-versioned-save.ts) saves with the version it started from. On `concurrency.conflict` it loads the newer record and lets the person decide.
7. **Analogy.** A box of standard building bricks.
8. **What to learn next.** Component composition, Radix primitives, Tailwind CSS, ARIA.

Filters of the ticket list live in the address, not in component state ([list-search.ts](../../frontend/src/features/tickets/list-search.ts)), so a filtered list can be sent as a link. The only things in `localStorage` are display preferences, through [storage.ts](../../frontend/src/lib/storage.ts).

## NOT IMPLEMENTED

- Live updates of an open page. The app polls the unread count; an open ticket does not notice somebody else's change by itself.
- Offline use, translations (English only), server-side rendering.
- Types generated from the API contract.
