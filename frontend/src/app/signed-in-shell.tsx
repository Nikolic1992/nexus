import { AppShell } from '@/components/layout/app-shell';
import { AccountMenu } from '@/features/auth/components/account-menu';
import { useCurrentUser } from '@/features/auth/current-user';
import { NotificationCentre } from '@/features/notifications/components/notification-centre';
import { GlobalSearch } from '@/features/tickets/components/global-search';

/** Fills the places of the layout that belong to a feature. */
export function SignedInShell() {
  const { permissions } = useCurrentUser();

  return (
    <AppShell
      permissions={permissions}
      search={<GlobalSearch />}
      notifications={<NotificationCentre />}
      accountMenu={<AccountMenu />}
    />
  );
}
