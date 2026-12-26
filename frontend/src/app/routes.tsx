import type { QueryClient } from '@tanstack/react-query';
import { redirect, type RouteObject } from 'react-router';
import { AppShell } from '@/components/layout/app-shell';
import { AccountMenu } from '@/features/auth/components/account-menu';
import { AuthLayout } from '@/features/auth/components/auth-layout';
import { SignedInArea } from '@/features/auth/components/signed-in-area';
import { requireGuest, requireUser } from '@/features/auth/route-guards';
import { systemStatusOptions } from '@/features/system/queries/system.options';
import { RouteError } from './route-error';
import { StartupScreen } from './startup-screen';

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
              <AppShell accountMenu={<AccountMenu />} />
            </SignedInArea>
          ),
          children: [
            // The Overview dashboard takes this address in Phase 4.
            { index: true, element: <></>, loader: () => redirect('/system/status') },
            {
              path: 'account',
              lazy: async () => {
                const { AccountPage } = await import('@/features/auth/pages/account-page');
                return { Component: AccountPage };
              },
            },
            {
              path: 'system/status',
              // Starts the request while the page's code downloads. Nothing waits for it here and its error
              // is ignored, because the page observes the same query and shows both states itself.
              loader: () => {
                queryClient.query(systemStatusOptions()).catch(() => undefined);
                return null;
              },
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
