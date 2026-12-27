import { cn } from 'cn';
import type { ReactNode } from 'react';
import { Checkbox } from '@/components/ui/checkbox';

interface LabelledCheckboxProps {
  checked: boolean;
  onChange: (checked: boolean) => void;
  disabled?: boolean;
  className?: string;
  children: ReactNode;
}

/** The words belong to the target too, which makes it large enough for a thumb. */
export function LabelledCheckbox({
  checked,
  onChange,
  disabled,
  className,
  children,
}: LabelledCheckboxProps) {
  return (
    <label
      className={cn(
        'flex min-h-9 w-fit items-center gap-2 text-sm',
        disabled ? 'text-muted-foreground' : 'cursor-pointer',
        className,
      )}
    >
      <Checkbox
        checked={checked}
        disabled={disabled}
        onChange={(event) => {
          onChange(event.target.checked);
        }}
      />
      {children}
    </label>
  );
}
