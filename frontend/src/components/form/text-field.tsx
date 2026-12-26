import { cn } from 'cn';
import { EyeIcon, EyeOffIcon } from 'lucide-react';
import { type ComponentProps, type ReactNode, useId, useState } from 'react';
import { Input } from '@/components/ui/input';
import { useFieldContext } from './form-context';

interface FieldProps {
  label: string;
  description?: string;
}

type TextFieldProps = FieldProps & Pick<ComponentProps<'input'>, 'type' | 'autoComplete' | 'inputMode'>;

export function TextField({ label, description, ...input }: TextFieldProps) {
  const { inputProps, frame } = useTextField({ label, description });
  return frame(<Input {...input} {...inputProps} />);
}

export function PasswordField({
  label,
  description,
  autoComplete,
}: FieldProps & { autoComplete: 'current-password' | 'new-password' }) {
  const [visible, setVisible] = useState(false);
  const { inputProps, frame } = useTextField({ label, description });
  const Icon = visible ? EyeOffIcon : EyeIcon;

  return frame(
    <div className="relative">
      <Input
        type={visible ? 'text' : 'password'}
        autoComplete={autoComplete}
        // A visible password is an ordinary text field, which browsers would otherwise correct and capitalise.
        autoCapitalize="none"
        spellCheck={false}
        {...inputProps}
        className="pr-10"
      />
      <button
        type="button"
        aria-pressed={visible}
        aria-label={`Show ${label.toLowerCase()}`}
        className="absolute inset-y-0 right-0 grid w-10 place-items-center rounded-r-md text-muted-foreground outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/50"
        onClick={() => {
          setVisible((value) => !value);
        }}
      >
        <Icon aria-hidden className="size-4" />
      </button>
    </div>,
  );
}

function useTextField({ label, description }: FieldProps) {
  const field = useFieldContext<string>();
  const id = useId();
  const messages = field.state.meta.errors.map(toMessage).filter((message) => message !== undefined);
  const hasError = messages.length > 0;
  const messageId = `${id}-message`;

  return {
    inputProps: {
      id,
      name: field.name,
      value: field.state.value,
      onBlur: field.handleBlur,
      onChange: (event: { target: { value: string } }) => {
        field.handleChange(event.target.value);
      },
      'aria-invalid': hasError,
      'aria-describedby': hasError || description ? messageId : undefined,
    },
    frame: (input: ReactNode) => (
      <div className="space-y-1.5">
        <label htmlFor={id} className="block text-sm font-medium">
          {label}
        </label>
        {input}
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

/** Zod reports issues as objects; messages from the server are plain strings. */
function toMessage(error: unknown): string | undefined {
  if (typeof error === 'string') return error;
  if (typeof error === 'object' && error !== null && 'message' in error) return String(error.message);
  return undefined;
}
