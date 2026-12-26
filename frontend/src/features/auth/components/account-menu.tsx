import { useMutation, useQueryClient } from '@tanstack/react-query';
import { LogOutIcon, UserRoundIcon } from 'lucide-react';
import { Link } from 'react-router';
import { Avatar } from '@/components/avatar';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { describeError } from '@/lib/api';
import { useCurrentUser } from '../current-user';
import { roleLabel } from '../labels';
import { signOutOptions } from '../mutations/auth.mutations';

export function AccountMenu() {
  const user = useCurrentUser();
  const signOut = useMutation(signOutOptions(useQueryClient()));

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button
          variant="ghost"
          size="sm"
          className="gap-2 px-1.5"
          aria-label={`Account: ${user.displayName}`}
        >
          <Avatar name={user.displayName} className="bg-primary text-primary-foreground" />
          <span className="hidden max-w-40 truncate sm:block">{user.displayName}</span>
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-60">
        <DropdownMenuLabel className="font-normal">
          <span className="block truncate font-medium">{user.displayName}</span>
          <span className="block truncate text-muted-foreground">{user.email}</span>
          <span className="mt-1 block text-xs text-muted-foreground">
            {user.roles.map(roleLabel).join(', ')}
          </span>
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuItem asChild>
          <Link to="/account">
            <UserRoundIcon aria-hidden />
            Your account
          </Link>
        </DropdownMenuItem>
        <DropdownMenuItem
          disabled={signOut.isPending}
          onSelect={(event) => {
            // Stays open, so a failure can be shown where the click happened.
            event.preventDefault();
            signOut.mutate();
          }}
        >
          <LogOutIcon aria-hidden />
          {signOut.isPending ? 'Signing out…' : 'Sign out'}
        </DropdownMenuItem>
        {signOut.error && (
          <p role="alert" className="px-2 py-1.5 text-sm text-tone-danger">
            You are still signed in. {describeError(signOut.error).title}.
          </p>
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
