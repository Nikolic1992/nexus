import type { Role } from './schemas/administration.schemas';

export const reachLabels: Record<Role['reach'], string> = {
  Organization: 'Everything in the organisation',
  Departments: 'The departments of their teams',
  Own: 'Only what they asked for',
};

/** "1 ticket", "1,204 tickets" */
export function counted(count: number, one: string, many = `${one}s`): string {
  return `${count.toLocaleString('en-GB')} ${count === 1 ? one : many}`;
}
