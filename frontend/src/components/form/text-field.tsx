import { EyeIcon, EyeOffIcon } from 'lucide-react';
import { type ComponentProps, useState } from 'react';
import { Input } from '@/components/ui/input';
import { NativeSelect } from '@/components/ui/native-select';
import { Textarea } from '@/components/ui/textarea';
import { type FieldProps, useTextField } from './use-field';

type TextFieldProps = FieldProps &
  Pick<
    ComponentProps<'input'>,
    'type' | 'autoComplete' | 'inputMode' | 'min' | 'max' | 'maxLength' | 'placeholder'
  >;

export function TextField({ label, description, isLabelHidden, ...input }: TextFieldProps) {
  const { inputProps, frame } = useTextField({ label, description, isLabelHidden });
  return frame(<Input {...input} {...inputProps} />);
}

export function TextAreaField({ label, description, rows }: FieldProps & { rows?: number }) {
  const { inputProps, frame } = useTextField({ label, description });
  return frame(<Textarea rows={rows} {...inputProps} />);
}

export interface SelectOption {
  value: string;
  label: string;
}

/** With a placeholder, the first entry means that nothing is chosen, and is stored as an empty string. */
export function SelectField({
  label,
  description,
  isLabelHidden,
  options,
  placeholder,
  disabled,
}: FieldProps & { options: readonly SelectOption[]; placeholder?: string; disabled?: boolean }) {
  const { inputProps, frame } = useTextField({ label, description, isLabelHidden });

  return frame(
    <NativeSelect disabled={disabled} {...inputProps}>
      {placeholder !== undefined && <option value="">{placeholder}</option>}
      {options.map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </NativeSelect>,
  );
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
