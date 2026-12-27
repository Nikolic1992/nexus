import { cn } from 'cn';
import { ChevronDownIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';

export interface FilterOption {
  value: string;
  label: ReactNode;
}

interface FilterMenuProps {
  label: string;
  options: readonly FilterOption[];
  selected: readonly string[];
  onChange: (selected: string[]) => void;
}

/** Several values can be chosen in one go; the menu stays open until it is dismissed. */
export function FilterMenu({ label, options, selected, onChange }: FilterMenuProps) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button
          variant="outline"
          size="sm"
          aria-label={selected.length > 0 ? `${label}, ${selected.length} selected` : label}
          className={cn('font-normal', selected.length > 0 && 'border-primary/50')}
        >
          {label}
          {selected.length > 0 && (
            <span className="rounded-sm bg-primary px-1 text-xs font-medium text-primary-foreground tabular-nums">
              {selected.length}
            </span>
          )}
          <ChevronDownIcon aria-hidden className="text-muted-foreground" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent
        align="start"
        className="max-h-[min(20rem,var(--radix-dropdown-menu-content-available-height))] min-w-48"
      >
        {options.length === 0 && <DropdownMenuItem disabled>Nothing to choose from</DropdownMenuItem>}
        {options.map(({ value, label: text }) => (
          <DropdownMenuCheckboxItem
            key={value}
            checked={selected.includes(value)}
            onCheckedChange={(checked) => {
              onChange(checked ? [...selected, value] : selected.filter((other) => other !== value));
            }}
            onSelect={(event) => {
              event.preventDefault();
            }}
          >
            {text}
          </DropdownMenuCheckboxItem>
        ))}
        {selected.length > 0 && (
          <>
            <DropdownMenuSeparator />
            <DropdownMenuItem
              onSelect={() => {
                onChange([]);
              }}
            >
              Clear
            </DropdownMenuItem>
          </>
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
