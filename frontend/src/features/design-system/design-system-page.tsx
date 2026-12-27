import type { ReactNode } from 'react';
import { Page } from '@/components/layout/page';
import { StatusBadge, type Tone } from '@/components/status-badge';
import { Button } from '@/components/ui/button';

const surfaces = [
  ['Background', 'bg-background'],
  ['Card', 'bg-card'],
  ['Muted', 'bg-muted'],
  ['Accent', 'bg-accent'],
  ['Sidebar', 'bg-sidebar'],
  ['Primary', 'bg-primary'],
] as const;

const tones: { tone: Tone; use: string }[] = [
  { tone: 'neutral', use: 'Closed work, low priority' },
  { tone: 'info', use: 'New and open work' },
  { tone: 'progress', use: 'Work in progress' },
  { tone: 'success', use: 'Resolved, target met' },
  { tone: 'warning', use: 'Waiting, target at risk, high priority' },
  { tone: 'danger', use: 'Target breached, critical priority' },
];

const charts = [
  ['What came in, or a single series', 'bg-chart-1'],
  ['What was resolved', 'bg-chart-2'],
] as const;

const typeScale = [
  ['Page title', 'text-2xl font-semibold'],
  ['Section title', 'text-lg font-semibold'],
  ['Body', 'text-base'],
  ['Dense body and tables', 'text-sm'],
  ['Metadata', 'text-xs text-muted-foreground'],
  ['NEX-000128', 'font-mono text-sm'],
] as const;

/** Development reference for the visual language. The route is not registered in production builds. */
export function DesignSystemPage() {
  return (
    <Page title="Design system" description="The tokens and components every NEXUS screen is built from.">
      <div className="space-y-8">
        <Section title="Surfaces">
          <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-6">
            {surfaces.map(([name, className]) => (
              <li key={name} className="text-sm">
                <div className={`mb-1.5 h-14 rounded-md border ${className}`} />
                {name}
              </li>
            ))}
          </ul>
        </Section>
        <Section title="Tones">
          <ul className="divide-y rounded-lg border bg-card">
            {tones.map(({ tone, use }) => (
              <li key={tone} className="flex items-center gap-4 px-4 py-2.5 text-sm">
                <span className="w-24">
                  <StatusBadge tone={tone} className="capitalize">
                    {tone}
                  </StatusBadge>
                </span>
                <span className="text-muted-foreground">{use}</span>
              </li>
            ))}
          </ul>
        </Section>
        <Section title="Charts">
          <ul className="space-y-2 text-sm">
            {charts.map(([use, className]) => (
              <li key={use} className="flex items-center gap-3">
                <span aria-hidden className={`h-2 w-24 rounded-r-sm ${className}`} />
                {use}
              </li>
            ))}
          </ul>
        </Section>
        <Section title="Typography">
          <ul className="space-y-3">
            {typeScale.map(([name, className]) => (
              <li key={name} className={className}>
                {name}
              </li>
            ))}
          </ul>
        </Section>
        <Section title="Buttons">
          <div className="flex flex-wrap gap-2">
            {(['default', 'secondary', 'outline', 'ghost', 'destructive'] as const).map((variant) => (
              <Button key={variant} variant={variant} size="sm" className="capitalize">
                {variant}
              </Button>
            ))}
            <Button size="sm" disabled>
              Disabled
            </Button>
          </div>
        </Section>
      </div>
    </Page>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section>
      <h2 className="mb-3 text-lg font-semibold">{title}</h2>
      {children}
    </section>
  );
}
