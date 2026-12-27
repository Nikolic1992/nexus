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

Features may import from `lib` and `components`. They do not import from each other's internals; `features/auth` and `features/directory` are the two that others build on. `features/dashboard` also builds on `features/tickets`, because its numbers are links to the ticket list: `ticketListPath(filters)` writes their addresses. ESLint enforces three rules: no `fetch` outside `lib/api/client.ts`, no inline `queryFn` in components, and no React Hook Form.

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
| Dashboard reports | 60 s | The server keeps them for a minute, so asking sooner gives the same answer |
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

Optimistic updates are limited to changes that are easy to undo and rarely fail: watching a ticket and marking a notification as read. Status, assignment and priority wait for the server, because each can be rejected with a 409 or 422.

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

`useAppForm` in `components/form` comes from TanStack's own `createFormHook`. It registers shared fields (`TextField`, `TextAreaField`, `SelectField`, `TagsField`, `PasswordField`, `SubmitButton`) without hiding the library's API. `serverErrors(error)` produces the argument for `setErrorMap` shown above. `Form` prevents the page reload and moves focus to the first invalid field. Each field links its message through `aria-describedby`, and the submit button is disabled while a submission is running. It takes the focus only once the click is complete: leaving a field removes its message, which would move the button away from under the pointer. The sign-in, registration and account pages are working examples.

## Tables: TanStack Table 9, server-driven

```tsx
const features = tableFeatures({ rowPaginationFeature, rowSortingFeature, rowSelectionFeature });
const helper = createColumnHelper<typeof features, TicketListItem>();
const columns = helper.columns([
  helper.accessor('number', { header: 'Number' }),
  helper.accessor('subject', { header: 'Subject', enableSorting: false }),
]);
const noRows: TicketListItem[] = [];

export function TicketTable() {
  const [pagination, setPagination] = useState<PaginationState>({ pageIndex: 0, pageSize: 25 });
  const [sorting, setSorting] = useState<SortingState>([{ id: 'number', desc: true }]);

  const { data } = useQuery(
    ticketQueries.list({
      page: pagination.pageIndex + 1,
      pageSize: pagination.pageSize,
      sort: sorting.map(({ id, desc }) => `${desc ? '-' : ''}${id}`).join(','),
    }),
  );

  const table = useTable({
    features,
    columns,
    data: data?.items ?? noRows,
    rowCount: data?.totalCount ?? 0,
    getRowId: (ticket) => ticket.id,
    manualPagination: true,
    manualSorting: true,
    state: { pagination, sorting },
    onPaginationChange: setPagination,
    onSortingChange: setSorting,
  });

  // Render table.getRowModel().rows with <table.FlexRender cell={cell} />
}
```

- `manualPagination` and `manualSorting` tell the table that the server has already done the work. The browser only ever holds one page.
- Page, sort and filter state lives in the URL, so views can be shared and the Back button works. The sample uses `useState` for brevity; the ticket list uses `useListSearch()`.
- Columns appear according to the width of the list (container queries), because the sidebar changes it as much as the window does. The narrowest lists show one block per ticket.
- Set `sortDescFirst: false`. Otherwise the table guesses the first direction from the first row.
- Row identity is the ticket's `id`, so a selection survives sorting and paging.
- Search input is debounced by 300 ms before it reaches the key. The replaced request is cancelled through its `AbortSignal`.
- "Select all matching" sends the filter to the server, not thousands of identifiers.
- Phase 5 extracts the shared `DataTable` once two real tables exist to design it from.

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
