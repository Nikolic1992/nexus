import * as React from 'react';
import { cn } from 'cn';

/** The browser's own checkbox. The third state stands for "some of them". */
function Checkbox({
  className,
  indeterminate = false,
  ...props
}: Omit<React.ComponentProps<'input'>, 'type' | 'ref'> & { indeterminate?: boolean }) {
  return (
    <input
      type="checkbox"
      data-slot="checkbox"
      ref={(element) => {
        if (element) element.indeterminate = indeterminate;
      }}
      className={cn(
        'size-4 shrink-0 cursor-pointer rounded-sm accent-primary outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50',
        className,
      )}
      {...props}
    />
  );
}

export { Checkbox };
