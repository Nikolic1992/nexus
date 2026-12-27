import { ChevronLeftIcon, ChevronRightIcon } from 'lucide-react';
import { useId } from 'react';
import { Button } from '@/components/ui/button';
import { NativeSelect } from '@/components/ui/native-select';
import { pageSizes } from './page-sizes';

export interface PaginationProps {
  page: number;
  pageSize: number;
  totalCount: number;
  onPageChange: (page: number) => void;
  onPageSizeChange: (pageSize: number) => void;
}

/** Works with pages that the server cut. */
export function Pagination({ page, pageSize, totalCount, onPageChange, onPageSizeChange }: PaginationProps) {
  const id = useId();
  const first = (page - 1) * pageSize + 1;
  const last = Math.min(page * pageSize, totalCount);

  return (
    <nav
      aria-label="Pages"
      className="flex flex-wrap items-center justify-between gap-3 border-t px-3 py-2 text-sm text-muted-foreground"
    >
      <p role="status" className="tabular-nums">
        {first.toLocaleString('en-GB')}–{last.toLocaleString('en-GB')} of {totalCount.toLocaleString('en-GB')}
      </p>
      <div className="flex items-center gap-2">
        <label htmlFor={id} className="max-sm:sr-only">
          Per page
        </label>
        <NativeSelect
          id={id}
          className="w-20"
          value={pageSize}
          onChange={(event) => {
            onPageSizeChange(Number(event.target.value));
          }}
        >
          {pageSizes.map((size) => (
            <option key={size}>{size}</option>
          ))}
        </NativeSelect>
        <Button
          variant="outline"
          size="icon-sm"
          aria-label="Previous page"
          disabled={page <= 1}
          onClick={() => {
            onPageChange(page - 1);
          }}
        >
          <ChevronLeftIcon aria-hidden />
        </Button>
        <Button
          variant="outline"
          size="icon-sm"
          aria-label="Next page"
          disabled={last >= totalCount}
          onClick={() => {
            onPageChange(page + 1);
          }}
        >
          <ChevronRightIcon aria-hidden />
        </Button>
      </div>
    </nav>
  );
}
