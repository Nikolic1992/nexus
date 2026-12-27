import { Skeleton } from '@/components/ui/skeleton';

export function ArticleSkeleton() {
  return (
    <div role="status" className="mx-auto w-full max-w-5xl px-4 py-6 sm:px-6 lg:py-8">
      <span className="sr-only">Loading article</span>
      <Skeleton className="h-8 w-2/3" />
      <Skeleton className="mt-4 h-5 w-72" />
      <Skeleton className="mt-8 h-64 max-w-prose" />
    </div>
  );
}
