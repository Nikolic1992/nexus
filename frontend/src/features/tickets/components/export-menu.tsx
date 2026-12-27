import { DownloadIcon } from 'lucide-react';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';

interface ExportMenuProps {
  pageCount: number;
  totalCount: number;
  isExporting: boolean;
  onExportPage: () => void;
  onExportAll: () => void;
}

export function ExportMenu({
  pageCount,
  totalCount,
  isExporting,
  onExportPage,
  onExportAll,
}: ExportMenuProps) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="outline" size="sm" className="font-normal" disabled={isExporting || pageCount === 0}>
          <DownloadIcon aria-hidden className="max-sm:hidden" />
          {isExporting ? 'Exporting…' : 'Export'}
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="min-w-56">
        <DropdownMenuItem onSelect={onExportPage}>This page ({pageCount}) as CSV</DropdownMenuItem>
        <DropdownMenuItem onSelect={onExportAll}>
          All {totalCount.toLocaleString('en-GB')} that match, as CSV
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
