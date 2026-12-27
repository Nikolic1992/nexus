import { Link } from 'react-router';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';

/** The same words for a draft of somebody else and for what never existed. */
export function ArticleMissing() {
  return (
    <Page title="Article not found">
      <p className="text-muted-foreground">It may have been deleted, or it is not published.</p>
      <Button asChild size="sm" className="mt-5">
        <Link to="/knowledge">Go to the knowledge base</Link>
      </Button>
    </Page>
  );
}
