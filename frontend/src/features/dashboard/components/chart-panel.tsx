import type { UseQueryResult } from '@tanstack/react-query';
import { ChartLineIcon, TableIcon } from 'lucide-react';
import { type ReactNode, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Panel, PanelBody, PanelEmpty } from './panel';

interface ChartPanelProps<TData> {
  title: string;
  describe: (data: TData) => string;
  query: UseQueryResult<TData>;
  isEmpty: (data: TData) => boolean;
  emptyText: string;
  chart: (data: TData) => ReactNode;
  table: (data: TData) => ReactNode;
  className?: string;
}

/** A chart and the same numbers as a table, for reading them exactly or without seeing the chart. */
export function ChartPanel<TData>({
  title,
  describe,
  query,
  isEmpty,
  emptyText,
  chart,
  table,
  className,
}: ChartPanelProps<TData>) {
  const [showsTable, setShowsTable] = useState(false);
  const Icon = showsTable ? ChartLineIcon : TableIcon;

  return (
    <Panel
      title={title}
      description={query.data && describe(query.data)}
      className={className}
      action={
        <Button
          variant="ghost"
          size="xs"
          aria-label={showsTable ? `Show ${title} as a chart` : `Show ${title} as a table`}
          onClick={() => {
            setShowsTable((value) => !value);
          }}
        >
          <Icon aria-hidden />
          {showsTable ? 'Chart' : 'Table'}
        </Button>
      }
    >
      <PanelBody query={query} loadingLabel={`Loading ${title}`}>
        {(data) =>
          isEmpty(data) ? (
            <PanelEmpty>{emptyText}</PanelEmpty>
          ) : showsTable ? (
            <div className="relative min-h-72 flex-1 border-t">
              <div
                role="group"
                aria-label={`${title} as a table`}
                // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- Or Safari cannot scroll it with the keyboard.
                tabIndex={0}
                className="absolute inset-0 overflow-y-auto outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset"
              >
                {table(data)}
              </div>
            </div>
          ) : (
            chart(data)
          )
        }
      </PanelBody>
    </Panel>
  );
}
