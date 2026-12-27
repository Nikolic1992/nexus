import type { QueryClient } from '@tanstack/react-query';
import type { RouteObject } from 'react-router';
import type { RouteHandle } from '@/components/layout/breadcrumbs';
import { AuthLayout } from '@/features/auth/components/auth-layout';
import { RequirePermission } from '@/features/auth/components/require-permission';
import { SignedInArea } from '@/features/auth/components/signed-in-area';
import { requireGuest, requireUser } from '@/features/auth/route-guards';
import { readPeriod } from '@/features/dashboard/period';
import { dashboardQueries } from '@/features/dashboard/queries/dashboard.options';
import { articleQueries } from '@/features/knowledge/queries/article.options';
import { systemStatusOptions } from '@/features/system/queries/system.options';
import { TicketCrumb } from '@/features/tickets/components/ticket-crumb';
import { readListSearch, toApiQuery } from '@/features/tickets/list-search';
import { ticketQueries } from '@/features/tickets/queries/ticket.options';
import { NotFoundPage, PageError, RouteError } from './route-error';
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
              errorElement: <PageError />,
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
                  handle: { crumb: 'Your account' } satisfies RouteHandle,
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
                  path: 'knowledge',
                  lazy: async () => {
                    const { ArticlesPage } = await import('@/features/knowledge/pages/articles-page');
                    return { Component: ArticlesPage };
                  },
                },
                {
                  path: 'knowledge/:articleId',
                  handle: { crumb: 'Article' } satisfies RouteHandle,
                  loader: ({ params: { articleId = '' } }) =>
                    preload(queryClient.query(articleQueries.article(articleId))),
                  lazy: async () => {
                    const { ArticlePage } = await import('@/features/knowledge/pages/article-page');
                    return { Component: ArticlePage };
                  },
                },
                {
                  element: <RequirePermission permission="knowledge.manage" />,
                  children: [
                    {
                      path: 'knowledge/new',
                      handle: { crumb: 'New article' } satisfies RouteHandle,
                      lazy: async () => {
                        const { ArticleEditorPage } =
                          await import('@/features/knowledge/pages/article-editor-page');
                        return { Component: ArticleEditorPage };
                      },
                    },
                    {
                      path: 'knowledge/:articleId/edit',
                      handle: { crumb: 'Edit article' } satisfies RouteHandle,
                      lazy: async () => {
                        const { ArticleEditorPage } =
                          await import('@/features/knowledge/pages/article-editor-page');
                        return { Component: ArticleEditorPage };
                      },
                    },
                  ],
                },
                {
                  path: 'notifications',
                  handle: { crumb: 'Notifications' } satisfies RouteHandle,
                  lazy: async () => {
                    const { NotificationsPage } =
                      await import('@/features/notifications/pages/notifications-page');
                    return { Component: NotificationsPage };
                  },
                },
                {
                  element: <RequirePermission permission="tickets.update" />,
                  children: [
                    {
                      path: 'customers',
                      lazy: async () => {
                        const { CustomersPage } = await import('@/features/directory/pages/customers-page');
                        return { Component: CustomersPage };
                      },
                    },
                    {
                      path: 'teams',
                      lazy: async () => {
                        const { TeamsPage } = await import('@/features/administration/pages/teams-page');
                        return { Component: TeamsPage };
                      },
                    },
                    {
                      path: 'departments',
                      lazy: async () => {
                        const { DepartmentsPage } =
                          await import('@/features/administration/pages/departments-page');
                        return { Component: DepartmentsPage };
                      },
                    },
                  ],
                },
                {
                  element: <RequirePermission permission="reports.read" />,
                  children: [
                    {
                      path: 'reports',
                      lazy: async () => {
                        const { ReportsPage } = await import('@/features/reports/pages/reports-page');
                        return { Component: ReportsPage };
                      },
                    },
                  ],
                },
                {
                  path: 'admin',
                  element: <RequirePermission permission="users.manage" />,
                  children: [
                    {
                      path: 'users',
                      lazy: async () => {
                        const { UsersPage } = await import('@/features/administration/pages/users-page');
                        return { Component: UsersPage };
                      },
                    },
                    {
                      path: 'roles',
                      lazy: async () => {
                        const { RolesPage } = await import('@/features/administration/pages/roles-page');
                        return { Component: RolesPage };
                      },
                    },
                  ],
                },
                {
                  path: 'admin',
                  element: <RequirePermission permission="departments.manage" />,
                  children: [
                    {
                      path: 'categories',
                      lazy: async () => {
                        const { CategoriesPage } =
                          await import('@/features/administration/pages/categories-page');
                        return { Component: CategoriesPage };
                      },
                    },
                  ],
                },
                {
                  path: 'admin',
                  element: <RequirePermission permission="settings.manage" />,
                  children: [
                    {
                      path: 'settings',
                      lazy: async () => {
                        const { SettingsPage } =
                          await import('@/features/administration/pages/settings-page');
                        return { Component: SettingsPage };
                      },
                    },
                  ],
                },
                {
                  path: 'admin',
                  element: <RequirePermission permission="audit.read" />,
                  children: [
                    {
                      path: 'audit-log',
                      lazy: async () => {
                        const { AuditLogPage } = await import('@/features/operations/pages/audit-log-page');
                        return { Component: AuditLogPage };
                      },
                    },
                  ],
                },
                {
                  path: 'admin',
                  element: <RequirePermission permission="operations.manage" />,
                  children: [
                    {
                      path: 'failed-work',
                      lazy: async () => {
                        const { FailedWorkPage } =
                          await import('@/features/operations/pages/failed-work-page');
                        return { Component: FailedWorkPage };
                      },
                    },
                  ],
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
                        const { BusinessHoursPage } =
                          await import('@/features/sla/pages/business-hours-page');
                        return { Component: BusinessHoursPage };
                      },
                    },
                    {
                      path: 'workflow-rules',
                      lazy: async () => {
                        const { WorkflowRulesPage } =
                          await import('@/features/sla/pages/workflow-rules-page');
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
                { path: '*', Component: NotFoundPage },
              ],
            },
          ],
        },
      ],
    },
  ];
}
