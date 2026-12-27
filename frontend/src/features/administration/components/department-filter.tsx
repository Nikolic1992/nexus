import { useQuery } from '@tanstack/react-query';
import { NativeSelect } from '@/components/ui/native-select';
import { directoryQueries } from '@/features/directory/queries/directory.options';

export function DepartmentFilter({
  value = '',
  otherOption,
  onChange,
}: {
  value: string | undefined;
  /** For what belongs to no department. */
  otherOption?: { value: string; label: string };
  onChange: (value: string[]) => void;
}) {
  const { data: departments } = useQuery(directoryQueries.departments());

  return (
    <NativeSelect
      aria-label="Department"
      className="w-52 [&>select]:h-8 [&>select]:text-sm"
      value={value}
      onChange={(event) => {
        onChange(event.target.value === '' ? [] : [event.target.value]);
      }}
    >
      <option value="">All departments</option>
      {otherOption && <option value={otherOption.value}>{otherOption.label}</option>}
      {departments?.map(({ id, name }) => (
        <option key={id} value={id}>
          {name}
        </option>
      ))}
      {/* An inactive one is not on offer, but a link can still ask for it. */}
      {departments &&
        value !== '' &&
        value !== otherOption?.value &&
        !departments.some(({ id }) => id === value) && <option value={value}>One that is not active</option>}
    </NativeSelect>
  );
}
