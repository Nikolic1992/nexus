import { z } from '@/lib/zod';
import { slaKinds, ticketPriorities } from '@/features/tickets/schemas/ticket.schemas';
import { formatWorkingTime } from '@/lib/format';
import type { BusinessHoursBody, PolicyBody, RuleBody } from '../api/sla.api';
import { MAX_TARGET_MINUTES, parseWorkingTime, WORKING_TIME_HINT } from '../working-time';
import {
  type BusinessHours,
  escalationTriggers,
  type SlaPolicy,
  weekDays,
  type WorkflowRule,
} from './sla.schemas';

// These match the limits on the server, which has the final word.
export const NAME_MAX_LENGTH = 80;
export const MAX_ESCALATIONS = 10;
const MAX_PERIODS = 28;
const MAX_POSITION = 1_000;

const name = z
  .string()
  .trim()
  .min(1, 'Enter a name.')
  .max(NAME_MAX_LENGTH, `Use ${NAME_MAX_LENGTH} characters or fewer.`);
const priorityOrNone = z.enum([...ticketPriorities, '']);

const wholeNumber = (from: number, to: number) => {
  const error = `Use a number from ${from} to ${to}.`;
  return z
    .string()
    .trim()
    .regex(/^\d{1,6}$/, error)
    .refine((text) => Number(text) >= from && Number(text) <= to, error);
};

/** Empty when nothing is measured. */
const workingTime = z.string().refine((text) => {
  if (text.trim() === '') return true;
  const minutes = parseWorkingTime(text);
  return minutes !== undefined && minutes >= 1 && minutes <= MAX_TARGET_MINUTES;
}, WORKING_TIME_HINT);
const targetSchema = z.object({ firstResponse: workingTime, resolution: workingTime });

export const policyFormSchema = z
  .object({
    name,
    departmentId: z.string(),
    businessHoursId: z.string().min(1, 'Choose business hours.'),
    warningPercent: wholeNumber(1, 99),
    targets: z
      .object({ Critical: targetSchema, High: targetSchema, Medium: targetSchema, Low: targetSchema })
      .refine(
        (targets) =>
          Object.values(targets).some(({ firstResponse, resolution }) => (firstResponse + resolution).trim()),
        'Enter at least one target.',
      ),
    escalations: z
      .array(
        z.object({
          kind: z.enum(slaKinds),
          trigger: z.enum(escalationTriggers),
          teamId: z.string(),
          priority: priorityOrNone,
        }),
      )
      .max(MAX_ESCALATIONS)
      .refine((all) => all.every(({ teamId, priority }) => teamId || priority), {
        error: 'Choose what each escalation does: a team, a priority or both.',
      }),
  })
  .refine(({ departmentId, escalations }) => departmentId || escalations.every(({ teamId }) => !teamId), {
    path: ['escalations'],
    error: 'Only the policy of a department can hand tickets to a team.',
  });

export const businessHoursFormSchema = z.object({
  name,
  periods: z
    .array(z.object({ day: z.enum(weekDays), opensAt: z.string(), closesAt: z.string() }))
    .min(1, 'Choose at least one working day.')
    .max(MAX_PERIODS, `Use ${MAX_PERIODS} periods or fewer.`)
    .refine((all) => all.every(({ opensAt, closesAt }) => opensAt && closesAt), {
      error: 'Enter when each period begins and ends.',
    }),
});

export const holidayFormSchema = z.object({ date: z.string().min(1, 'Choose a day.'), name });

export const ruleFormSchema = z
  .object({
    name,
    isActive: z.boolean(),
    position: wholeNumber(1, MAX_POSITION),
    departmentId: z.string(),
    categoryId: z.string(),
    priorities: z.array(z.enum(ticketPriorities)),
    teamId: z.string(),
    assigneeId: z.string(),
    setPriority: priorityOrNone,
  })
  .refine(({ departmentId, categoryId, priorities }) => departmentId || categoryId || priorities.length > 0, {
    path: ['priorities'],
    error: 'Choose at least one condition.',
  })
  .refine(({ teamId, setPriority }) => teamId || setPriority, {
    path: ['teamId'],
    error: 'Choose at least one action.',
  });

export type PolicyForm = z.input<typeof policyFormSchema>;
export type BusinessHoursForm = z.input<typeof businessHoursFormSchema>;
export type RuleForm = z.input<typeof ruleFormSchema>;

export function toPolicyForm(policy: SlaPolicy | undefined): PolicyForm {
  const targetOf = (priority: (typeof ticketPriorities)[number]) => {
    const target = policy?.targets.find((candidate) => candidate.priority === priority);
    const text = (minutes: number | null | undefined) => (minutes ? formatWorkingTime(minutes) : '');
    return { firstResponse: text(target?.firstResponseMinutes), resolution: text(target?.resolutionMinutes) };
  };

  return {
    name: policy?.name ?? '',
    departmentId: policy?.department?.id ?? '',
    businessHoursId: policy?.businessHours.id ?? '',
    warningPercent: String(policy?.warningPercent ?? 80),
    targets: {
      Critical: targetOf('Critical'),
      High: targetOf('High'),
      Medium: targetOf('Medium'),
      Low: targetOf('Low'),
    },
    escalations: (policy?.escalations ?? []).map(({ kind, trigger, team, priority }) => ({
      kind,
      trigger,
      teamId: team?.id ?? '',
      priority: priority ?? '',
    })),
  };
}

export function toPolicyBody(form: PolicyForm): PolicyBody {
  return {
    name: form.name.trim(),
    departmentId: form.departmentId || null,
    businessHoursId: form.businessHoursId,
    warningPercent: Number(form.warningPercent),
    targets: ticketPriorities.map((priority) => ({
      priority,
      firstResponseMinutes: parseWorkingTime(form.targets[priority].firstResponse) ?? null,
      resolutionMinutes: parseWorkingTime(form.targets[priority].resolution) ?? null,
    })),
    escalations: form.escalations.map(({ kind, trigger, teamId, priority }) => ({
      kind,
      trigger,
      teamId: teamId || null,
      priority: priority || null,
    })),
  };
}

export function toBusinessHoursForm(hours: BusinessHours | undefined): BusinessHoursForm {
  return {
    name: hours?.name ?? '',
    periods:
      hours?.periods ??
      weekDays.slice(0, 5).map((day) => ({ day, opensAt: '09:00:00', closesAt: '17:00:00' })),
  };
}

export function toBusinessHoursBody({ name: text, periods }: BusinessHoursForm): BusinessHoursBody {
  return { name: text.trim(), periods };
}

export function toRuleForm(rule: WorkflowRule | undefined): RuleForm {
  return {
    name: rule?.name ?? '',
    isActive: rule?.isActive ?? true,
    position: String(rule?.position ?? 100),
    departmentId: rule?.department?.id ?? '',
    categoryId: rule?.category?.id ?? '',
    priorities: rule?.priorities ?? [],
    teamId: rule?.team?.id ?? '',
    assigneeId: rule?.assignee?.id ?? '',
    setPriority: rule?.setPriority ?? '',
  };
}

export function toRuleBody(form: RuleForm): RuleBody {
  return {
    name: form.name.trim(),
    isActive: form.isActive,
    position: Number(form.position),
    departmentId: form.departmentId || null,
    categoryId: form.categoryId || null,
    priorities: form.priorities,
    teamId: form.teamId || null,
    assigneeId: form.assigneeId || null,
    setPriority: form.setPriority || null,
  };
}
