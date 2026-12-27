import { useSelector } from '@tanstack/react-form';
import type { ComponentProps } from 'react';
import { Button } from '@/components/ui/button';
import { useFormContext } from './form-context';

type SubmitButtonProps = Omit<
  ComponentProps<typeof Button>,
  'type' | 'children' | 'onClick' | 'onMouseDown'
> & {
  label: string;
  pendingLabel: string;
};

/**
 * Takes the focus when the click arrives, not when the mouse button goes down. Leaving a field removes its
 * message, which would move this button away from under the pointer and lose the click. Pressing Enter in a
 * field also clicks this button, with a detail of 0, and must leave the focus in the field.
 */
export function SubmitButton({ label, pendingLabel, disabled, ...props }: SubmitButtonProps) {
  const form = useFormContext();
  const isSubmitting = useSelector(form.store, (state) => state.isSubmitting);

  return (
    <Button
      type="submit"
      disabled={isSubmitting || disabled}
      onMouseDown={(event) => {
        event.preventDefault();
      }}
      onClick={(event) => {
        if (event.detail > 0) event.currentTarget.focus();
      }}
      {...props}
    >
      {isSubmitting ? pendingLabel : label}
    </Button>
  );
}
