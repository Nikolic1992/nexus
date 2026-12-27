import type { UseQueryResult } from '@tanstack/react-query';
import { ChartLineIcon, TableIcon } from 'lucide-react';
import { type ReactNode, useState } from 'react';
import { Button } from '@/components/ui/button';
import type { DashboardTrends } from '../schemas/dashboard.schemas';
import { Panel, PanelBody, PanelEmpty } from './panel';

interface ChartPanelProps {
  title: string;
  describe: (trends: DashboardTrends) => string;
  query: UseQueryResult<DashboardTrends>;
  isEmpty: (trends: DashboardTrends) => boolean;
  emptyText: string;
  chart: (trends: DashboardTrends) => ReactNode;
  table: (trends: DashboardTrends) => ReactNode;
  className?: string;
}

/** A chart and the same numbers as a table, for reading them exactly or without seeing the chart. */
export function ChartPanel({
  title,
  describe,
  query,
  isEmpty,
  emptyText,
  chart,
  table,
  className,
}: ChartPanelProps) {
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
        {(trends) =>
          isEmpty(trends) ? (
            <PanelEmpty>{emptyText}</PanelEmpty>
          ) : showsTable ? (
            // The scroll area can be reached by keyboard through the links inside it.
            <div className="relative min-h-72 flex-1 border-t">
              <div className="absolute inset-0 overflow-y-auto">{table(trends)}</div>
            </div>
          ) : (
            chart(trends)
          )
        }
      </PanelBody>
    </Panel>
  );
}
