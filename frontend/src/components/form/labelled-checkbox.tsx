import { cn } from 'cn';
import type { ReactNode } from 'react';
import { Checkbox } from '@/components/ui/checkbox';

interface LabelledCheckboxProps {
  checked: boolean;
  onChange: (checked: boolean) => void;
  className?: string;
  children: ReactNode;
}

/** The words belong to the target too, which makes it large enough for a thumb. */
export function LabelledCheckbox({ checked, onChange, className, children }: LabelledCheckboxProps) {
  return (
    <label className={cn('flex h-9 w-fit cursor-pointer items-center gap-2 text-sm', className)}>
      <Checkbox
        checked={checked}
        onChange={(event) => {
          onChange(event.target.checked);
        }}
      />
      {children}
    </label>
  );
}
