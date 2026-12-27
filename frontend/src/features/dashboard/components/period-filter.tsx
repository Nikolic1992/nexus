import { cn } from 'cn';
import { CalendarIcon } from 'lucide-react';
import { useState } from 'react';
import { z } from '@/lib/zod';
import { useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { isDay } from '@/features/tickets/list-search';
import { formatDays } from '@/lib/format';
import { countDays, MAX_DAYS, type Period, presets } from '../period';
import type { DashboardSummary } from '../schemas/dashboard.schemas';

const segment =
  'h-7 rounded-[5px] px-2.5 text-sm whitespace-nowrap text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring aria-pressed:bg-card aria-pressed:font-medium aria-pressed:text-foreground aria-pressed:shadow-xs dark:aria-pressed:bg-accent';

interface PeriodFilterProps {
  period: Period;
  /** The days that are shown now, as the server worked them out. */
  shown: DashboardSummary['period'] | undefined;
  onChange: (period: Period) => void;
}

export function PeriodFilter({ period, shown, onChange }: PeriodFilterProps) {
  const [isOpen, setIsOpen] = useState(false);
  const isCustom = period.preset === 'custom';

  return (
    <div
      role="group"
      aria-label="Period"
      className="flex max-w-full flex-wrap items-center gap-0.5 rounded-md bg-muted p-0.5"
    >
      {presets.map(({ value, label }) => (
        <button
          key={value}
          type="button"
          aria-pressed={period.preset === value}
          className={segment}
          onClick={() => {
            onChange({ preset: value });
          }}
        >
          {label}
        </button>
      ))}
      <Popover open={isOpen} onOpenChange={setIsOpen}>
        <PopoverTrigger
          aria-pressed={isCustom}
          className={cn(segment, 'inline-flex items-center gap-1.5 [&_svg]:size-3.5')}
        >
          <CalendarIcon aria-hidden />
          {isCustom ? formatDays(period.from, period.to) : 'Custom'}
        </PopoverTrigger>
        <PopoverContent align="end" aria-label="Custom period">
          <CustomPeriodForm
            from={isCustom ? period.from : (shown?.from ?? '')}
            to={isCustom ? period.to : (shown?.to ?? '')}
            today={shown?.today}
            onSubmit={(from, to) => {
              setIsOpen(false);
              onChange({ preset: 'custom', from, to });
            }}
          />
        </PopoverContent>
      </Popover>
    </div>
  );
}

function periodFormSchema(today: string | undefined) {
  return z
    .object({
      from: z.string().refine(isDay, 'Choose the first day.'),
      to: z
        .string()
        .refine(isDay, 'Choose the last day.')
        .refine((to) => today === undefined || to <= today, 'Choose a day that is not in the future.'),
    })
    .refine(({ from, to }) => from <= to, {
      path: ['to'],
      error: 'The last day must not be before the first.',
    })
    .refine(({ from, to }) => from > to || countDays(from, to) <= MAX_DAYS, {
      path: ['to'],
      error: `Choose ${MAX_DAYS} days or fewer.`,
    });
}

interface CustomPeriodFormProps {
  from: string;
  to: string;
  today: string | undefined;
  onSubmit: (from: string, to: string) => void;
}

function CustomPeriodForm({ from, to, today, onSubmit }: CustomPeriodFormProps) {
  const form = useAppForm({
    defaultValues: { from, to },
    validators: { onSubmit: periodFormSchema(today) },
    onSubmit: ({ value }) => {
      onSubmit(value.from, value.to);
    },
  });

  return (
    <Form className="space-y-3" onSubmit={() => form.handleSubmit()}>
      <form.AppField name="from">
        {(field) => <field.TextField label="First day" type="date" max={today} />}
      </form.AppField>
      <form.AppField name="to">
        {(field) => <field.TextField label="Last day" type="date" max={today} />}
      </form.AppField>
      <form.AppForm>
        <form.SubmitButton label="Show period" pendingLabel="Show period" size="sm" className="w-full" />
      </form.AppForm>
    </Form>
  );
}
