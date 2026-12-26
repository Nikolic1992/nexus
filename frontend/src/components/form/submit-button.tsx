import { useSelector } from '@tanstack/react-form';
import type { ComponentProps } from 'react';
import { Button } from '@/components/ui/button';
import { useFormContext } from './form-context';

type SubmitButtonProps = Omit<ComponentProps<typeof Button>, 'type' | 'children'> & {
  label: string;
  pendingLabel: string;
};

export function SubmitButton({ label, pendingLabel, ...props }: SubmitButtonProps) {
  const form = useFormContext();
  const isSubmitting = useSelector(form.store, (state) => state.isSubmitting);

  return (
    <Button type="submit" disabled={isSubmitting} {...props}>
      {isSubmitting ? pendingLabel : label}
    </Button>
  );
}
