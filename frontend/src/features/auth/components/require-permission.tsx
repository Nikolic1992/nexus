import { Outlet } from 'react-router';
import { Page } from '@/components/layout/page';
import { useCurrentUser } from '../current-user';

/** Explains instead of showing a page full of refusals. The API refuses in any case. */
export function RequirePermission({ permission }: { permission: string }) {
  if (useCurrentUser().permissions.includes(permission)) return <Outlet />;

  return (
    <Page title="No access">
      <p className="text-muted-foreground">
        Your role does not include this page. An administrator can tell you who looks after it.
      </p>
    </Page>
  );
}
