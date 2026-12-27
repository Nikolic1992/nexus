# Frontend architecture

```
src/app/                  Providers, routes, query client defaults
src/lib/api/              The only code that calls fetch
src/components/ui/        shadcn/ui components (generated, then owned by us)
src/components/layout/    Application shell
src/features/<name>/
  api/                    One function per endpoint: typed in, validated out
  queries/                Key factory and queryOptions() factories
  mutations/              mutationOptions() factories and cache updates
  schemas/                Zod schemas; types are inferred from them
  components/  pages/
```

Features may import from `lib` and `components`. They do not import from each other's internals; `features/auth` and `features/directory` are the two that others build on. `features/dashboard` and `features/reports` also build on `features/tickets`, because their numbers are links to the ticket list: `ticketListPath(filters)` writes their addresses. Reports take the period and the charts from the dashboard. `features/sla` takes priorities and SLA wording from tickets.

`features/administration` manages users, roles, departments, teams, categories and settings, `features/operations` the audit log and failed work, `features/notifications` the notification centre, and `features/knowledge` the help articles, whose suggestions the page for new tickets shows. ESLint enforces three rules: no `fetch` outside `lib/api/client.ts`, no inline `queryFn` in components, and no React Hook Form.

`features/tickets` is the fullest example of this structure. `features/directory` holds what several features need to choose from: departments, teams, categories, tags and people. The examples below are shortened.

## API client

`apiRequest(path, { schema, signal, … })` returns data that has passed its Zod schema, or throws one of three errors:

| Error | Meaning | Retried |
| --- | --- | --- |
| `ApiError` | The server answered with a failure; carries `status`, `code`, `fieldErrors`, `traceId` | 5xx and 429 only |
| `NetworkError` | No answer arrived | Yes, twice |
| `ContractError` | The response does not match the schema | No |

Validating responses costs little and turns a silent API change into a clear error at the boundary. `describeError()` gives every screen the same wording.

A 401 triggers one shared refresh that all waiting requests join; each request is then repeated once. A second 401 signs the user out, so a refresh loop is impossible. If the server cannot be reached during a refresh, the request fails with `NetworkError` and the user stays signed in.

## Session

| Part | Job |
| --- | --- |
| `lib/api/authentication.ts` | Holds the access token in memory. Knows nothing about features |
| `features/auth/session-refresh.ts` | Refreshes once per tab, and in turn across tabs through the Web Locks API |
| `features/auth/session.ts` | Moves the query cache between users: clears it on sign-out and when a different user appears |
| `sessionOptions()` | Who is signed in, as an ordinary query. The first read restores the session from the cookie |
| `requireUser`, `requireGuest` | Router middleware. It runs before every loader below it, so no page asks for data before the session is known |
| `SignedInArea`, `useCurrentUser()` | Provides the user to components, and leaves for the sign-in page when the session ends |

After signing in, the user returns to the page they asked for. That address comes from the URL, so `readReturnPath` accepts only addresses on this site.

These parts decide what to show. The API authorises every request itself.

## Queries: `queryOptions()` as the single source of truth

```ts
import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { fetchTicket, fetchTickets } from '../api/tickets.api';
import type { TicketListParams } from '../schemas/tickets.schemas';

export const ticketKeys = {
  all: ['tickets'] as const,
  lists: () => [...ticketKeys.all, 'list'] as const,
  list: (params: TicketListParams) => [...ticketKeys.lists(), params] as const,
  details: () => [...ticketKeys.all, 'detail'] as const,
  detail: (id: string) => [...ticketKeys.details(), id] as const,
};

export const ticketQueries = {
  list: (params: TicketListParams) =>
    queryOptions({
      queryKey: ticketKeys.list(params),
      queryFn: ({ signal }) => fetchTickets(params, signal),
      placeholderData: keepPreviousData,
    }),
  detail: (id: string) =>
    queryOptions({
      queryKey: ticketKeys.detail(id),
      queryFn: ({ signal }) => fetchTicket(id, signal),
    }),
};
```

One factory serves every use, with full type inference:

```ts
useQuery(ticketQueries.detail(id)); // component
queryClient.query(ticketQueries.detail(id)).catch(() => undefined); // prefetch on hover or in a loader
await queryClient.query({ ...ticketQueries.detail(id), staleTime: 'static' }); // use the cache, else fetch
queryClient.setQueryData(ticketQueries.detail(id).queryKey, ticket); // typed cache write
```

> **Changed from the brief.** It asks for `prefetchQuery` and `ensureQueryData`. Both are deprecated in the installed TanStack Query (5.108) and will be removed in the next major version. `queryClient.query()` replaces them, as shown above.

Keys are hierarchical. Invalidating `ticketKeys.lists()` refreshes every filtered list and leaves details alone.

| Data | `staleTime` | Why |
| --- | --- | --- |
| Default | 30 s | Avoids refetching while moving between pages |
| Departments, categories | 5 min | Rarely change |
| Ticket detail, comments, history | 5 s | People act on them, so they are checked again whenever they are shown. The seconds let the request from the route's loader serve the page as well |
| Dashboard and reports | 60 s | The server keeps them for a minute, so asking sooner gives the same answer |
| Number of unread notifications | 15 s, and asked every 60 s while the tab is visible | [ADR 0010](adr/0010-notifications.md) |
| Consequences of a deactivation | 0 | A warning has to show the present |
| Dashboard activity | 0 | Someone who returns from a ticket expects to see what they did |

**Mutations** are factories too:

```ts
export function createTicketOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: createTicket,
    onSuccess: (ticket) => {
      queryClient.setQueryData(ticketQueries.detail(ticket.id).queryKey, ticket);
      return queryClient.invalidateQueries({ queryKey: ticketKeys.lists() });
    },
  });
}
```

Creating tickets and comments sends an `Idempotency-Key` from `useIdempotencyKey()`. The key stays the same while the content does, so pressing the button again after a lost answer cannot create a second record. Only these mutations retry by themselves.

Optimistic updates are limited to a change that is easy to undo and rarely fails: watching a ticket. Status, assignment and priority wait for the server, because each can be rejected with a 409 or 422.

### When two people change one ticket

| Where | On a 409 |
| --- | --- |
| Edit dialog | Loads the latest version and moves the typed text onto it (`edit-form.ts`). Untouched fields take the new values. Fields that both people changed keep the typed value and show the other one beside it, with "Use theirs". Nothing is saved until the user saves again |
| Assignment, status, deletion | Reloads the ticket and says that nothing was saved, so the user decides on what they now see |

`PATCH` sends only the fields the user changed.

## Forms: TanStack Form with Zod

The Zod schema validates in the browser through Standard Schema. The API validates again with FluentValidation and is the authority. Its field errors return to the same inputs.

```tsx
export function CreateTicketForm({ onCreated }: { onCreated: (id: string) => void }) {
  const createTicket = useMutation(createTicketOptions(useQueryClient()));

  const form = useAppForm({
    defaultValues,
    validators: { onSubmit: createTicketSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        const ticket = await createTicket.mutateAsync(value);
        onCreated(ticket.id);
      } catch (error) {
        // Field messages go next to their inputs; anything else is shown from createTicket.error.
        if (error instanceof ApiError) {
          formApi.setErrorMap({ onSubmit: { form: undefined, fields: error.fieldErrors } });
        }
      }
    },
  });

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        void form.handleSubmit();
      }}
    >
      <form.AppField name="subject">{(field) => <field.TextField label="Subject" />}</form.AppField>
      <form.AppForm>
        <form.SubmitButton label="Create ticket" />
      </form.AppForm>
    </form>
  );
}
```

`useAppForm` in `components/form` comes from TanStack's own `createFormHook`. It registers shared fields (`TextField`, `TextAreaField`, `SelectField`, `TagsField`, `PasswordField`, `SubmitButton`, `LeaveGuard`) without hiding the library's API. `serverErrors(error)` produces the argument for `setErrorMap` shown above. `Form` prevents the page reload and moves focus to the first invalid field. Each field links its message through `aria-describedby`, and the submit button is disabled while a submission is running. It takes the focus only once the click is complete: leaving a field removes its message, which would move the button away from under the pointer. The sign-in, registration and account pages are working examples.

A message about a group of fields, such as "Enter at least one target", belongs to the group and not to an input. TanStack Form keeps it, and refuses to submit, until the group itself changes. Submit such forms with `submitAfresh(form)`, which drops old messages first.

A form that is part of a page, and not of a dialog, contains `<form.LeaveGuard what="Your reply" />`. It asks before a link, the back button or closing the tab loses what was written. Whoever calls `navigate` after saving does so inside `onSubmit`, where it stays silent, or resets the form first.

## Going from page to page

A browser does three things when it loads a page that an application has to do by itself. `AppShell` does them for every page:

- `usePageChange` starts a new page at its top, and returns to the old position on the way back. The keyboard goes on from the new page when the link that led there is gone. A filter or a tab leaves the page where it is.
- `PageAnnouncer` reads out the title of each new page to screen readers. Every page therefore needs a `<title>` of its own.
- A page that fails, or does not exist, is replaced inside the application (`PageError`, `NotFoundPage`), so that the navigation stays.

## Content security policy

`content-security-policy.ts` writes the policy into the built `index.html`. The policy allows scripts, pictures, fonts and requests of our own origin only. Development runs without it, so check anything new against a production build: `npm run build`, then `npm run preview`.

- No inline scripts, no `eval`, no `data:` pictures, and nothing from another server.
- Import `z` from `@/lib/zod`, not from `zod`. Zod would otherwise try whether it may compile code, and the browser would report each attempt. The linter checks this.
- Style elements are allowed, because dialogs and menus write one to hold the page behind them still.

The headers that a page cannot set for itself are in [`deploy/nginx.conf`](../deploy/nginx.conf).

## Tables: TanStack Table 9, server-driven

Every list uses `components/data-table`. A page brings the columns, the query and the actions:

```tsx
const model = useDataTable({ id: 'tickets', columns: ticketColumns, rows, getRowId, sort, onSortChange, selection });

<ColumnMenu model={model} />
<DataTable model={model} label="Tickets" query={query} loadingLabel="Loading tickets" empty={…} />
```

`pages/ticket-list-page.tsx` uses everything. `pages/queues-page.tsx` is the smallest example.

| Part | Job |
| --- | --- |
| `useDataTable` | Joins sorting, selection and columns. The server filters, sorts and pages; the browser holds one page |
| `DataTable` | Loading, error, empty and filled states |
| `useRowSelection`, `SelectionBar` | What is selected, and the actions for it |
| `useColumnLayout`, `ColumnMenu` | Which columns, in which order and width. Kept in this browser under `nexus.table.<id>` |

- **State.** Page, sort and filters live in the URL, so views can be shared and the Back button works. The ticket list uses `useListSearch()`.
- **Width.** `meta.from` is the width of the list, not of the window, from which a column has room. Columns without room are named in `crowdedOut`, and the first column shows what matters from them. Below 672 px only the first column is left. A column that someone switches on stays, and the table scrolls sideways instead.
- **Selection** survives paging and sorting. It ends when the filters change, because it would then hold rows that nobody can see. "Select all matching" sends the filter, not thousands of identifiers.
- **Keyboard.** A row is two stops, checkbox and link. Whatever dragging does, the column menu does too.
- Search input is debounced by 300 ms before it reaches the key. The replaced request is cancelled through its `AbortSignal`.
- Set `sortDescFirst` on dates and priorities. The other columns begin in ascending order.

- **Columns made in a component** go into `useState(() => …)`. New ones on every render rebuild every cell, and the button that opened a dialog is gone when the focus should return to it.

### Management pages

All lists that administrators manage work alike. What they share is in `components/managed`: `ManagedPage` is the page itself, and `useManagedList()` keeps page, order and filters in the address. `useVersionedSave()` handles a conflict: nothing is saved, the typed text stays, and the user either replaces the other version knowingly or loads it.

Before something is deactivated, or somebody loses a role or a team, the dialog asks the server what that means and says it with numbers. The save button waits for the answer. When the server says that it would refuse, the reason is shown instead. `mayChange` and `mayGrant` decide what is offered; the interface has no rules of its own about who may do what.

`RequirePermission` around the routes explains a missing permission instead of showing failed requests. The API refuses in any case.

### Help articles

- **Only `Markdown` may show the text of an article.** It builds React elements from a fixed list and never HTML ([ADR 0012](adr/0012-knowledge-base.md)). To support more of Markdown, add the element to `allowed` and to `components`, and an attempt to abuse it to `markdown.test.tsx`. Links go through `safeAddress`.
- The library is loaded with the pages that show articles, not with the application.
- `ArticleSuggestions` must not get in the way of a ticket: no retry, no error, no movement, no stop between two fields, and links in a new tab. `new-ticket-page.test.tsx` checks this.
- `isSortable` on `ManagedPage` allows sorting in a list that starts in an order without a column, here by relevance.

### Bulk changes, exports and saved views

- `BulkDialog` counts what matches again before it asks, and lists every refused ticket with its reason afterwards. It keeps the tickets and versions from the moment it opened.
- `apiDownload()` returns a file only when all of it has arrived. A broken download throws `NetworkError` and saves nothing. The proxy in front of the API must pass on a broken connection; `vite.config.ts` does this for development.
- `?saved=<id>` only names the open view. The filters stand beside it in the address, so a link also works for people who do not have the view.

### Notifications

- `NotificationCentre` in the top bar shows the unread number and, once opened, the latest notifications. `/notifications` has all of them.
- Opening one marks it as read. "Mark all as read" sends the time of the newest one on screen, so one that arrives at that moment stays unread.
- `notification-text.ts` words every kind. An unknown kind fails in the Zod schema, not silently.
- `NoteField` offers colleagues after `@`. The people picked are sent as identifiers beside the text. A name that is deleted from the text is no longer sent.

### Global search

`GlobalSearch` in the top bar opens with a click or Ctrl/⌘ K. It asks the ticket list for eight results, so the same visibility applies. Results of an earlier text are faded and cannot be opened: Enter then searches the list for what is in the field.

## SLA countdowns

- `useNow()` gives all countdowns one shared 15-second clock, which stops when none is on screen.
- `currentState()` turns a target into "Breached" as soon as its deadline passes, without waiting for the server.
- `SlaCountdown` always has an icon and a word for the state, so it does not depend on colour. `sla: null` means that this person is not told, and nothing is shown.

## Dashboard and charts

- The period lives in the address: `?range=7d`, or `?from=2027-01-01&to=2027-01-31`. The server decides which day is today and returns the exact days, which links to the list then use.
- Each panel is its own query, so each loads and fails alone. While another period loads, the old figures stay visible, faded.
- Charts use Recharts, which loads after the page because it is larger than the rest of it. Bars with a label and a number are ordinary lists of links (`BarList`).
- Every chart has a legend when it shows more than one series, a tooltip for mouse and arrow keys, an accessible name, and a button that shows the same numbers as a table. In the table the numbers are links.
- Series take `--chart-1` (what came in, or a single series) and `--chart-2` (what was resolved). Both were checked for colour blindness and contrast in both themes. Text never takes a series colour.
- Format days from the API with `formatDays`. `new Date('2027-01-31')` is midnight in London, which is the day before in New York.
- jsdom has no layout, so charts draw nothing in tests. Tests read the table instead.

## Design language

- **Colour means something.** Petrol marks what you can act on. Six tones (neutral, info, progress, success, warning, danger) mark state, always next to a text label.
- **Dense, not cramped.** Body text is 14 px and table text is 13 px. Numbers use tabular figures.
- **Type.** Geist for the interface, Geist Mono for identifiers such as `NEX-000128`.
- **Internal is unmistakable.** An internal note differs from a public reply in colour, dashed outline, lock icon and wording, and so does the form that writes it.
- **No dead ends.** A navigation item is added together with its page. Pages below one name themselves in the breadcrumb through their route's `handle`.
- Text and background token pairs were checked against WCAG AA contrast in both themes.

Run the app in development and open `/dev/design-system` to see the tokens.

## Testing

Tests render the real routes, providers and API client, and replace only the network. They query by role and label, so they also catch missing accessible names.
