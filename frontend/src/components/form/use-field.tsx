import { cn } from 'cn';
import { type ReactNode, useId } from 'react';
import { useFieldContext } from './form-context';

export interface FieldProps {
  label: string;
  description?: string;
  /** For fields whose name is written once for a whole row or column. It is still read out. */
  isLabelHidden?: boolean;
}

/** Connects any control to its form field, its label and the message below it. */
export function useFieldFrame({ label, description, isLabelHidden = false }: FieldProps) {
  const field = useFieldContext<unknown>();
  const id = useId();
  const messages = field.state.meta.errors.map(toMessage).filter((message) => message !== undefined);
  const hasError = messages.length > 0;
  const messageId = `${id}-message`;

  return {
    controlProps: {
      id,
      name: field.name,
      onBlur: field.handleBlur,
      'aria-invalid': hasError,
      'aria-describedby': hasError || description ? messageId : undefined,
    },
    frame: (control: ReactNode) => (
      <div className="space-y-1.5">
        <label htmlFor={id} className={isLabelHidden ? 'sr-only' : 'block text-sm font-medium'}>
          {label}
        </label>
        {control}
        {(hasError || description) && (
          <p
            id={messageId}
            className={cn('text-sm', hasError ? 'text-tone-danger' : 'text-muted-foreground')}
          >
            {hasError ? messages[0] : description}
          </p>
        )}
      </div>
    ),
  };
}

/** The same for an ordinary input that holds text. */
export function useTextField(props: FieldProps) {
  const field = useFieldContext<string>();
  const { controlProps, frame } = useFieldFrame(props);

  return {
    inputProps: {
      ...controlProps,
      value: field.state.value,
      onChange: (event: { target: { value: string } }) => {
        field.handleChange(event.target.value);
      },
    },
    frame,
  };
}

/** Zod reports issues as objects; messages from the server are plain strings. */
function toMessage(error: unknown): string | undefined {
  if (typeof error === 'string') return error;
  if (typeof error === 'object' && error !== null && 'message' in error) return String(error.message);
  return undefined;
}
