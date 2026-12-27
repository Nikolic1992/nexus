import { PlusIcon, XIcon } from 'lucide-react';
import { LabelledCheckbox } from '@/components/form/labelled-checkbox';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { type WeekDay, weekDays, type WorkingPeriod } from '../schemas/sla.schemas';
import { clockTime } from '../working-time';

interface WeekEditorProps {
  value: readonly WorkingPeriod[];
  onChange: (periods: WorkingPeriod[]) => void;
  hasError: boolean;
}

/** One line for each day. A day can have several periods, for a break or for a night shift. */
export function WeekEditor({ value, onChange, hasError }: WeekEditorProps) {
  const of = (day: WeekDay) => value.filter((period) => period.day === day);
  const replace = (day: WeekDay, periods: WorkingPeriod[]) => {
    onChange(weekDays.flatMap((other) => (other === day ? periods : of(other))));
  };

  function open(day: WeekDay) {
    // The day before is the best guess: most weeks are regular.
    const before = weekDays.slice(0, weekDays.indexOf(day)).findLast((other) => of(other).length > 0);
    const pattern = before ? of(before) : [{ day, opensAt: '09:00:00', closesAt: '17:00:00' }];
    replace(
      day,
      pattern.map((period) => ({ ...period, day })),
    );
  }

  return (
    <ul className="divide-y rounded-md border">
      {weekDays.map((day) => {
        const periods = of(day);

        return (
          <li key={day} className="flex flex-wrap items-start gap-x-4 gap-y-1 px-3 py-1.5">
            <LabelledCheckbox
              className="w-32"
              checked={periods.length > 0}
              onChange={(isChecked) => {
                if (isChecked) open(day);
                else replace(day, []);
              }}
            >
              {day}
            </LabelledCheckbox>
            {periods.length === 0 ? (
              <span className="flex h-9 items-center text-sm text-muted-foreground">Closed</span>
            ) : (
              <div className="order-last min-w-0 basis-full space-y-1 pb-1.5 sm:order-none sm:flex-1 sm:basis-0 sm:pb-0">
                {periods.map((period, index) => (
                  <PeriodLine
                    key={index}
                    name={periods.length > 1 ? `${day}, period ${index + 1}` : day}
                    period={period}
                    hasError={hasError}
                    onChange={(changes) => {
                      replace(
                        day,
                        periods.map((other, at) => (at === index ? { ...other, ...changes } : other)),
                      );
                    }}
                    onRemove={
                      periods.length > 1
                        ? () => {
                            replace(
                              day,
                              periods.filter((_, at) => at !== index),
                            );
                          }
                        : undefined
                    }
                  />
                ))}
              </div>
            )}
            {periods.length > 0 && (
              <Button
                type="button"
                variant="ghost"
                size="icon"
                aria-label={`Add another period on ${day}`}
                title="Add another period"
                className="ml-auto text-muted-foreground"
                onClick={() => {
                  replace(day, [...periods, { day, opensAt: '', closesAt: '' }]);
                }}
              >
                <PlusIcon aria-hidden />
              </Button>
            )}
          </li>
        );
      })}
    </ul>
  );
}

function PeriodLine({
  name,
  period,
  hasError,
  onChange,
  onRemove,
}: {
  name: string;
  period: WorkingPeriod;
  hasError: boolean;
  onChange: (changes: Partial<WorkingPeriod>) => void;
  onRemove: (() => void) | undefined;
}) {
  const [opens, closes] = [clockTime(period.opensAt), clockTime(period.closesAt)];
  const time = (label: string, field: 'opensAt' | 'closesAt') => (
    <Input
      type="time"
      aria-label={`${name}, ${label}`}
      aria-invalid={hasError && period[field] === ''}
      className="w-36 min-w-0 shrink"
      value={clockTime(period[field])}
      onChange={(event) => {
        onChange({ [field]: event.target.value && `${event.target.value}:00` });
      }}
    />
  );

  return (
    <div className="flex flex-wrap items-center gap-2 text-sm max-sm:[&>input]:flex-1">
      {time('from', 'opensAt')}
      <span aria-hidden>–</span>
      {time('to', 'closesAt')}
      {opens && closes && closes <= opens && (
        <span className="text-muted-foreground">
          {opens === '00:00' && closes === '00:00' ? 'all day' : closes === '00:00' ? 'midnight' : 'next day'}
        </span>
      )}
      {onRemove && (
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          aria-label={`Remove ${name}`}
          className="text-muted-foreground"
          onClick={onRemove}
        >
          <XIcon aria-hidden />
        </Button>
      )}
    </div>
  );
}
