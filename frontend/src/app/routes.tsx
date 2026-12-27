import type { QueryClient } from '@tanstack/react-query';
import type { RouteObject } from 'react-router';
import type { RouteHandle } from '@/components/layout/breadcrumbs';
import { AuthLayout } from '@/features/auth/components/auth-layout';
import { RequirePermission } from '@/features/auth/components/require-permission';
import { SignedInArea } from '@/features/auth/components/signed-in-area';
import { requireGuest, requireUser } from '@/features/auth/route-guards';
import { readPeriod } from '@/features/dashboard/period';
import { dashboardQueries } from '@/features/dashboard/queries/dashboard.options';
import { systemStatusOptions } from '@/features/system/queries/system.options';
import { TicketCrumb } from '@/features/tickets/components/ticket-crumb';
import { readListSearch, toApiQuery } from '@/features/tickets/list-search';
import { ticketQueries } from '@/features/tickets/queries/ticket.options';
import { RouteError } from './route-error';
import { SignedInShell } from './signed-in-shell';
import { StartupScreen } from './startup-screen';

/**
 * Starts a request while the page's code downloads. Nothing waits for it here and its error is ignored,
 * because the page observes the same query and shows both states itself.
 */
function preload(request: Promise<unknown>) {
  request.catch(() => undefined);
  return null;
}

export function createRoutes(queryClient: QueryClient): RouteObject[] {
  return [
    {
      errorElement: <RouteError />,
      hydrateFallbackElement: <StartupScreen />,
      children: [
        {
          middleware: [requireGuest(queryClient)],
          element: <AuthLayout />,
          children: [
            {
              path: 'sign-in',
              lazy: async () => {
                const { SignInPage } = await import('@/features/auth/pages/sign-in-page');
                return { Component: SignInPage };
              },
            },
            {
              path: 'register',
              lazy: async () => {
                const { RegisterPage } = await import('@/features/auth/pages/register-page');
                return { Component: RegisterPage };
              },
            },
          ],
        },
        {
          middleware: [requireUser(queryClient)],
          element: (
            <SignedInArea>
              <SignedInShell />
            </SignedInArea>
          ),
          children: [
            {
              index: true,
              loader: ({ request }) => {
                const period = readPeriod(new URL(request.url).searchParams);
                return preload(
                  Promise.all([
                    queryClient.query(dashboardQueries.summary(period)),
                    queryClient.query(dashboardQueries.trends(period)),
                    queryClient.query(dashboardQueries.breakdowns(period)),
                  ]),
                );
              },
              lazy: async () => {
                const { OverviewPage } = await import('@/features/dashboard/pages/overview-page');
                return { Component: OverviewPage };
              },
            },
            {
              path: 'account',
              lazy: async () => {
                const { AccountPage } = await import('@/features/auth/pages/account-page');
                return { Component: AccountPage };
              },
            },
            {
              path: 'tickets',
              loader: ({ request }) => {
                const search = readListSearch(new URL(request.url).searchParams);
                return preload(queryClient.query(ticketQueries.list(toApiQuery(search))));
              },
              lazy: async () => {
                const { TicketListPage } = await import('@/features/tickets/pages/ticket-list-page');
                return { Component: TicketListPage };
              },
            },
            {
              path: 'queues',
              loader: () => preload(queryClient.query(ticketQueries.queues())),
              lazy: async () => {
                const { QueuesPage } = await import('@/features/tickets/pages/queues-page');
                return { Component: QueuesPage };
              },
            },
            {
              path: 'tickets/new',
              handle: { crumb: 'New ticket' } satisfies RouteHandle,
              lazy: async () => {
                const { NewTicketPage } = await import('@/features/tickets/pages/new-ticket-page');
                return { Component: NewTicketPage };
              },
            },
            {
              path: 'tickets/:ticketId',
              handle: { crumb: <TicketCrumb /> } satisfies RouteHandle,
              loader: ({ params: { ticketId = '' } }) =>
                preload(
                  Promise.all([
                    queryClient.query(ticketQueries.detail(ticketId)),
                    queryClient.infiniteQuery(ticketQueries.comments(ticketId)),
                  ]),
                ),
              // Changing the tab changes the address as well, but not the ticket.
              shouldRevalidate: ({ currentParams, nextParams }) =>
                currentParams.ticketId !== nextParams.ticketId,
              lazy: async () => {
                const { TicketPage } = await import('@/features/tickets/pages/ticket-page');
                return { Component: TicketPage };
              },
            },
            {
              path: 'admin',
              element: <RequirePermission permission="sla.manage" />,
              children: [
                {
                  path: 'sla-policies',
                  lazy: async () => {
                    const { SlaPoliciesPage } = await import('@/features/sla/pages/sla-policies-page');
                    return { Component: SlaPoliciesPage };
                  },
                },
                {
                  path: 'business-hours',
                  lazy: async () => {
                    const { BusinessHoursPage } = await import('@/features/sla/pages/business-hours-page');
                    return { Component: BusinessHoursPage };
                  },
                },
                {
                  path: 'workflow-rules',
                  lazy: async () => {
                    const { WorkflowRulesPage } = await import('@/features/sla/pages/workflow-rules-page');
                    return { Component: WorkflowRulesPage };
                  },
                },
              ],
            },
            {
              path: 'system/status',
              loader: () => preload(queryClient.query(systemStatusOptions())),
              lazy: async () => {
                const { SystemStatusPage } = await import('@/features/system/pages/system-status-page');
                return { Component: SystemStatusPage };
              },
            },
            ...(import.meta.env.DEV
              ? [
                  {
                    path: 'dev/design-system',
                    lazy: async () => {
                      const { DesignSystemPage } =
                        await import('@/features/design-system/design-system-page');
                      return { Component: DesignSystemPage };
                    },
                  },
                ]
              : []),
          ],
        },
      ],
    },
  ];
}
