import { NativeSelect } from '@/components/ui/native-select';

interface ActiveFilterProps {
  /** "true", "false" or nothing for all. */
  value: string | undefined;
  onChange: (value: string[]) => void;
}

export function ActiveFilter({ value = '', onChange }: ActiveFilterProps) {
  return (
    <NativeSelect
      aria-label="Status"
      className="w-40 [&>select]:h-8 [&>select]:text-sm"
      value={value}
      onChange={(event) => {
        onChange(event.target.value === '' ? [] : [event.target.value]);
      }}
    >
      <option value="">Any status</option>
      <option value="true">Active</option>
      <option value="false">Deactivated</option>
    </NativeSelect>
  );
}
