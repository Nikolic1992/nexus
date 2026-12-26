import { describe, expect, it } from 'vitest';
import { ticket } from '@/test/ticket-data';
import { changesSince, rebase, toEditForm } from './edit-form';

describe('Editing a ticket', () => {
  it('sends only the fields that were changed, and null for an emptied one', () => {
    const base = { ...ticket, dueAt: '2027-01-08T12:00:00Z', category: { id: 'cat-hw', name: 'Hardware' } };
    const form = { ...toEditForm(base), dueAt: '', categoryId: '', priority: 'Low' as const };

    expect(changesSince(base, form)).toEqual({ dueAt: null, categoryId: null, priority: 'Low' });
    expect(changesSince(base, toEditForm(base))).toEqual({});
  });

  it('ignores the order of tags', () => {
    const base = { ...ticket, tags: ['a', 'b'] };

    expect(changesSince(base, { ...toEditForm(base), tags: ['b', 'a'] })).toEqual({});
  });

  it('keeps typed text on a newer version and takes everything else from there', () => {
    const latest = { ...ticket, version: 5, subject: 'Their subject', priority: 'Low' as const };
    const form = { ...toEditForm(ticket), subject: 'My subject', description: 'My description' };

    const { merged, overlaps } = rebase(ticket, latest, form);

    expect(merged).toMatchObject({ subject: 'My subject', description: 'My description', priority: 'Low' });
    expect(overlaps).toEqual([{ field: 'subject', label: 'Subject', theirs: 'Their subject' }]);
  });

  it('sees no overlap when both people made the same change', () => {
    const latest = { ...ticket, priority: 'Low' as const };

    expect(rebase(ticket, latest, { ...toEditForm(ticket), priority: 'Low' }).overlaps).toEqual([]);
  });
});
