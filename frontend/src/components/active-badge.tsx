import { StatusBadge } from './status-badge';

/** Whether something can still be chosen, or somebody can still sign in. */
export function ActiveBadge({ isActive }: { isActive: boolean }) {
  return (
    <StatusBadge tone={isActive ? 'success' : 'neutral'}>{isActive ? 'Active' : 'Deactivated'}</StatusBadge>
  );
}
