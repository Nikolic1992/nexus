import { formatDateTime, fromDateTimeInput, toDateTimeInput } from '@/lib/format';
import type { UpdateTicketBody } from './api/tickets.api';
import type { EditTicketForm } from './schemas/ticket-form.schemas';
import type { TicketDetail } from './schemas/ticket.schemas';

type Field = keyof EditTicketForm;

const fieldLabels: Record<Field, string> = {
  subject: 'Subject',
  description: 'Description',
  priority: 'Priority',
  categoryId: 'Category',
  dueAt: 'Due',
  tags: 'Tags',
};
const fields = Object.keys(fieldLabels) as Field[];

export function toEditForm(ticket: TicketDetail): EditTicketForm {
  return {
    subject: ticket.subject,
    description: ticket.description,
    priority: ticket.priority,
    categoryId: ticket.category?.id ?? '',
    dueAt: toDateTimeInput(ticket.dueAt),
    tags: ticket.tags,
  };
}

function differs(a: EditTicketForm, b: EditTicketForm, field: Field): boolean {
  return field === 'tags' ? a.tags.toSorted().join() !== b.tags.toSorted().join() : a[field] !== b[field];
}

/**
 * Only what this person changed. Sending every field would undo changes that a colleague made to the
 * others in the meantime.
 */
export function changesSince(base: TicketDetail, form: EditTicketForm): Omit<UpdateTicketBody, 'version'> {
  const before = toEditForm(base);
  const changed = (field: Field) => differs(before, form, field);

  return {
    ...(changed('subject') && { subject: form.subject }),
    ...(changed('description') && { description: form.description }),
    ...(changed('priority') && { priority: form.priority }),
    ...(changed('categoryId') && { categoryId: form.categoryId || null }),
    ...(changed('dueAt') && { dueAt: fromDateTimeInput(form.dueAt) }),
    ...(changed('tags') && { tags: form.tags }),
  };
}

export interface Overlap {
  field: Field;
  label: string;
  /** What the field says now, in words. */
  theirs: string;
}

/**
 * Moves unsaved work onto a newer version of the ticket. Fields this person left alone take the new
 * value. Fields that both sides changed keep the text typed here and are returned as overlaps.
 */
export function rebase(base: TicketDetail, latest: TicketDetail, form: EditTicketForm) {
  const [before, now] = [toEditForm(base), toEditForm(latest)];
  const merged: EditTicketForm = { ...form };
  const overlaps: Overlap[] = [];

  for (const field of fields) {
    if (!differs(before, now, field)) continue;

    if (!differs(before, form, field)) {
      Object.assign(merged, { [field]: now[field] });
    } else if (differs(now, form, field)) {
      overlaps.push({ field, label: fieldLabels[field], theirs: describe(latest, field) });
    }
  }

  return { merged, overlaps };
}

function describe(ticket: TicketDetail, field: Field): string {
  switch (field) {
    case 'categoryId':
      return ticket.category?.name ?? 'None';
    case 'dueAt':
      return ticket.dueAt === null ? 'No date' : formatDateTime(ticket.dueAt);
    case 'tags':
      return ticket.tags.join(', ') || 'None';
    default:
      return ticket[field];
  }
}
