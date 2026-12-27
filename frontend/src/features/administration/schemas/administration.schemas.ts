import { z } from '@/lib/zod';

const count = z.number();
const referenceSchema = z.object({ id: z.string(), name: z.string() });
const versioned = { id: z.string(), version: z.number() };

/** From the most access to the least. */
export const roleNames = ['SuperAdmin', 'Admin', 'Manager', 'Agent', 'Requester'] as const;
const roleNameSchema = z.enum(roleNames);

export const userSchema = z.object({
  ...versioned,
  displayName: z.string(),
  email: z.string(),
  roles: z.array(z.string()),
  isActive: z.boolean(),
  teams: z.array(z.object({ id: z.string(), name: z.string(), department: z.string() })),
  createdAt: z.string(),
  /** False for people with more access than this user, and for this user. */
  mayChange: z.boolean(),
});

export const userImpactSchema = z.object({
  openTickets: count,
  workflowRules: count,
  savedViews: count,
  isLastSuperAdmin: z.boolean(),
});

/** A role is known by its name, which takes the place of an identifier. */
export const roleSchema = z
  .object({
    name: roleNameSchema,
    reach: z.enum(['Own', 'Departments', 'Organization']),
    permissions: z.array(z.string()),
    /** What this role can be given at all. */
    allowed: z.array(z.string()),
    people: count,
    version: z.number(),
    mayGrant: z.boolean(),
    mayChange: z.boolean(),
  })
  .transform((role) => ({ ...role, id: role.name }));

export const managedDepartmentSchema = z.object({
  ...versioned,
  key: z.string(),
  name: z.string(),
  description: z.string().nullable(),
  isActive: z.boolean(),
  teams: count,
  people: count,
  openTickets: count,
  updatedAt: z.string(),
});

export const departmentImpactSchema = z.object({
  openTickets: count,
  people: count,
  workflowRules: count,
  slaPolicies: count,
  savedViews: count,
  articles: count,
  /** Why it cannot be deactivated now, in the server's words. */
  blocker: z.string().nullable(),
});

export const managedTeamSchema = z.object({
  ...versioned,
  name: z.string(),
  department: referenceSchema,
  isActive: z.boolean(),
  members: count,
  openTickets: count,
  updatedAt: z.string(),
});

export const teamImpactSchema = z.object({
  openTickets: count,
  peopleLosingDepartment: count,
  ticketsReleased: count,
  workflowRules: count,
  escalations: count,
  savedViews: count,
  blocker: z.string().nullable(),
});

export const teamMemberSchema = z.object({
  id: z.string(),
  displayName: z.string(),
  email: z.string(),
  role: z.string().nullable(),
  isActive: z.boolean(),
  /** False when the membership has no effect at present. */
  countsAsStaff: z.boolean(),
});

export const memberImpactSchema = z.object({ losesDepartment: z.boolean(), ticketsReleased: count });

export const managedCategorySchema = z.object({
  ...versioned,
  name: z.string(),
  department: referenceSchema,
  isActive: z.boolean(),
  openTickets: count,
  updatedAt: z.string(),
});

export const categoryImpactSchema = z.object({
  openTickets: count,
  workflowRules: count,
  savedViews: count,
  articles: count,
});

/** There is one of these, so its identifier is made up here for the shared editor. */
export const settingsSchema = z
  .object({ timeZone: z.string(), openTickets: count, version: z.number(), updatedAt: z.string() })
  .transform((settings) => ({ ...settings, id: 'settings' }));

export type RoleName = z.infer<typeof roleNameSchema>;
export type ManagedUser = z.infer<typeof userSchema>;
export type UserImpact = z.infer<typeof userImpactSchema>;
export type Role = z.infer<typeof roleSchema>;
export type ManagedDepartment = z.infer<typeof managedDepartmentSchema>;
export type DepartmentImpact = z.infer<typeof departmentImpactSchema>;
export type ManagedTeam = z.infer<typeof managedTeamSchema>;
export type TeamImpact = z.infer<typeof teamImpactSchema>;
export type TeamMember = z.infer<typeof teamMemberSchema>;
export type MemberImpact = z.infer<typeof memberImpactSchema>;
export type ManagedCategory = z.infer<typeof managedCategorySchema>;
export type CategoryImpact = z.infer<typeof categoryImpactSchema>;
export type OrganizationSettings = z.infer<typeof settingsSchema>;
