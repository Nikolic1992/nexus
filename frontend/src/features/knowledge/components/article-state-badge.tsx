import { StatusBadge } from '@/components/status-badge';
import type { ArticleState } from '../schemas/article.schemas';

export function ArticleStateBadge({ state }: { state: ArticleState }) {
  return <StatusBadge tone={state === 'Published' ? 'success' : 'neutral'}>{state}</StatusBadge>;
}
