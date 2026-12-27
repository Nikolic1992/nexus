import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { Link } from 'react-router';
import { useDebouncedValue } from '@/lib/use-debounced-value';
import { articleQueries } from '../queries/article.options';

/** What the server takes. */
const LONGEST_SUBJECT = 200;

/**
 * Articles that may answer what somebody is about to ask. It keeps out of the way of the form: its room is
 * reserved, so nothing moves when an answer arrives, it is no stop between two fields, and when it fails there
 * is simply nothing to see. A narrow window shows only the best match, in one line.
 */
export function ArticleSuggestions({ subject, className }: { subject: string; className?: string }) {
  const asked = useDebouncedValue(subject.trim().slice(0, LONGEST_SUBJECT), 400);
  const { data: articles = [] } = useQuery(articleQueries.suggestions(asked));
  const count = articles.length;

  return (
    <aside aria-label="Help articles" className={cn('text-sm', className)}>
      <p role="status" className="sr-only">
        {count > 0 &&
          `${count === 1 ? 'One help article' : `${count} help articles`} may answer this already. You find ${count === 1 ? 'it' : 'them'} after the form.`}
      </p>
      {count > 0 && (
        <div className="flex animate-in gap-2 fade-in-0 xl:block xl:rounded-lg xl:border xl:bg-card xl:p-4">
          <h2 className="shrink-0 leading-6 text-muted-foreground xl:font-semibold xl:text-foreground">
            Already answered?
          </h2>
          <ul className="min-w-0 xl:mt-2 xl:space-y-2">
            {articles.map(({ id, title }) => (
              <li key={id} className="not-first:max-xl:hidden">
                {/* Here the page would be left, and what was typed with it. */}
                <Link
                  to={`/knowledge/${id}`}
                  target="_blank"
                  className="block truncate rounded-sm leading-6 text-primary underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring xl:leading-snug xl:whitespace-normal"
                >
                  {title}
                  <span className="sr-only"> (opens in a new tab)</span>
                </Link>
              </li>
            ))}
          </ul>
        </div>
      )}
    </aside>
  );
}
