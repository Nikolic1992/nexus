import type { ComponentProps, SubmitEvent } from 'react';

type FormProps = Omit<ComponentProps<'form'>, 'onSubmit' | 'noValidate'> & { onSubmit: () => Promise<void> };

/** Submits without reloading, then moves focus to the first field that needs attention. */
export function Form({ onSubmit, ...props }: FormProps) {
  async function submit(form: HTMLFormElement) {
    await onSubmit();
    requestAnimationFrame(() => {
      form.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    });
  }

  return (
    <form
      noValidate
      onSubmit={(event: SubmitEvent<HTMLFormElement>) => {
        event.preventDefault();
        void submit(event.currentTarget);
      }}
      {...props}
    />
  );
}
