import type { SelectOption } from '@/components/form/text-field';

/**
 * What a list offers, together with what is chosen now. A team that is no longer active is not offered,
 * and without this the list would show another choice than the one that is stored.
 */
export function optionsWith(
  offered: readonly { id: string; name: string }[],
  current: { id: string; name: string } | null | undefined,
): SelectOption[] {
  const options = offered.map(({ id, name }) => ({ value: id, label: name }));
  if (current && !options.some(({ value }) => value === current.id)) {
    options.push({ value: current.id, label: `${current.name} (no longer available)` });
  }
  return options;
}
