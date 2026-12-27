import { mutationOptions, type QueryClient } from '@tanstack/react-query';
import { dashboardKeys } from '@/features/dashboard/queries/dashboard.keys';
import { ticketKeys } from '@/features/tickets/queries/ticket.keys';
import {
  type BusinessHoursBody,
  deleteBusinessHours,
  deleteHoliday,
  deletePolicy,
  deleteRule,
  type HolidayBody,
  type PolicyBody,
  postBusinessHours,
  postHoliday,
  postPolicy,
  postRule,
  putBusinessHours,
  putPolicy,
  putRule,
  type RuleBody,
} from '../api/sla.api';
import { slaKeys } from '../queries/sla.keys';

/** What an editor saves: a new record without a version, or a change based on one. */
export interface Save<TBody> {
  base: { id: string; version: number } | undefined;
  body: TBody;
}

/** A change to policies or hours moves the deadlines of every open ticket. */
function refresh(queryClient: QueryClient) {
  void queryClient.invalidateQueries({ queryKey: ticketKeys.lists() });
  void queryClient.invalidateQueries({ queryKey: ticketKeys.details() });
  void queryClient.invalidateQueries({ queryKey: dashboardKeys.all });
  return queryClient.invalidateQueries({ queryKey: slaKeys.all });
}

export function savePolicyOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ base, body }: Save<PolicyBody>) =>
      base ? putPolicy(base.id, { ...body, version: base.version }) : postPolicy(body),
    onSuccess: () => refresh(queryClient),
  });
}

export function deletePolicyOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ id, version }: { id: string; version: number }) => deletePolicy(id, version),
    onSettled: () => refresh(queryClient),
  });
}

export function saveBusinessHoursOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ base, body }: Save<BusinessHoursBody>) =>
      base ? putBusinessHours(base.id, { ...body, version: base.version }) : postBusinessHours(body),
    onSuccess: () => refresh(queryClient),
  });
}

export function deleteBusinessHoursOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ id, version }: { id: string; version: number }) => deleteBusinessHours(id, version),
    onSettled: () => refresh(queryClient),
  });
}

/** Adding and removing both change the version, so only one of them runs at a time. */
export const holidaysChangeKey = (hoursId: string) => [
  ...slaKeys.item('business-hours', hoursId),
  'holidays',
];

export function addHolidayOptions(queryClient: QueryClient, hoursId: string) {
  return mutationOptions({
    mutationKey: holidaysChangeKey(hoursId),
    mutationFn: (body: HolidayBody & { version: number }) => postHoliday(hoursId, body),
    // Also after a failure: somebody else may have changed the list, and the next attempt needs their version.
    onSettled: () => refresh(queryClient),
  });
}

export function removeHolidayOptions(queryClient: QueryClient, hoursId: string) {
  return mutationOptions({
    mutationKey: holidaysChangeKey(hoursId),
    mutationFn: ({ holidayId, version }: { holidayId: string; version: number }) =>
      deleteHoliday(hoursId, holidayId, version),
    onSettled: () => refresh(queryClient),
  });
}

export function saveRuleOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ base, body }: Save<RuleBody>) =>
      base ? putRule(base.id, { ...body, version: base.version }) : postRule(body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: slaKeys.all }),
  });
}

export function deleteRuleOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ id, version }: { id: string; version: number }) => deleteRule(id, version),
    onSettled: () => queryClient.invalidateQueries({ queryKey: slaKeys.all }),
  });
}
