import { describe, expect, it } from 'vitest';
import { actorName, displayValue, summaryOf } from './activity-text';
import type { SlaTarget, TicketSla } from './schemas/ticket.schemas';
import { countdownOf, currentState, explanationOf, mostUrgent } from './sla';

const now = Date.parse('2027-01-04T12:00:00Z');
const at = (time: string) => `2027-01-04T${time}:00Z`;

function sla(changes: Partial<TicketSla>): TicketSla {
  return { kind: 'Resolution', state: 'OnTrack', dueAt: at('13:20'), remainingMinutes: null, ...changes };
}

function target(changes: Partial<SlaTarget>): SlaTarget {
  return { ...sla({}), isMissed: false, targetMinutes: 240, completedAt: null, ...changes };
}

describe('SLA countdown', () => {
  it.each([
    [sla({}), '1 h 20 min left'],
    [sla({ dueAt: at('12:00') }), '< 1 min late'],
    [sla({ state: 'Breached', dueAt: at('09:00') }), '3 h late'],
    [sla({ state: 'Paused', dueAt: null, remainingMinutes: 245 }), 'Paused, 4 h 5 min left'],
    [sla({ state: 'Paused', dueAt: null }), 'Paused'],
    [sla({ dueAt: null }), 'No deadline'],
  ])('%# says how long', (value, text) => {
    expect(countdownOf(value, now)).toBe(text);
  });

  it('is breached at the deadline itself, before the server has said so', () => {
    expect(currentState(sla({ dueAt: at('12:00') }), now - 1)).toBe('OnTrack');
    expect(currentState(sla({ dueAt: at('12:00') }), now)).toBe('Breached');
    expect(currentState(sla({ state: 'Paused', dueAt: null }), now)).toBe('Paused');
    expect(currentState(sla({ dueAt: null }), now)).toBe('OnTrack');
  });

  it('explains what it leaves out', () => {
    expect(explanationOf(sla({ kind: 'FirstResponse' }))).toMatch(/^First response due \d Jan 2027, /);
    expect(explanationOf(sla({ state: 'Paused', dueAt: null }))).toMatch(/requester has to answer/);
    expect(explanationOf(sla({ dueAt: null }))).toBe('Resolution');
  });
});

describe('The most urgent target', () => {
  it('is the worst, and of equals the earliest', () => {
    const response = target({ kind: 'FirstResponse', dueAt: at('14:00') });

    expect(mostUrgent([response, target({})], now)?.kind).toBe('Resolution');
    expect(mostUrgent([target({ dueAt: null }), response], now)?.kind).toBe('FirstResponse');
    expect(mostUrgent([response, target({ dueAt: null })], now)?.kind).toBe('FirstResponse');
    expect(mostUrgent([target({}), { ...response, state: 'AtRisk' }], now)?.kind).toBe('FirstResponse');
    // On track according to the server, but its deadline has passed since.
    expect(mostUrgent([{ ...response, state: 'AtRisk' }, target({ dueAt: at('11:59') })], now)).toMatchObject(
      {
        kind: 'Resolution',
        state: 'Breached',
      },
    );
  });

  it('is never a completed one', () => {
    expect(mostUrgent([target({ state: null, completedAt: at('11:00') })], now)).toBeUndefined();
    expect(mostUrgent([], now)).toBeUndefined();
  });
});

describe('Automation in the activity', () => {
  const event = (action: string, field: string, to: string) => ({
    action,
    isInternal: true,
    changes: [{ field, from: null, to }],
  });

  it('is told in words', () => {
    expect(summaryOf(event('SlaBreached', 'target', 'FirstResponse'))).toBe(
      'noticed a missed deadline: first response',
    );
    expect(summaryOf(event('RuleApplied', 'rule', 'Critical IT'))).toBe('applied the rule “Critical IT”');
    expect(displayValue('trigger', 'Approaching')).toBe('The deadline is close');
    expect(displayValue('target', 'FirstResponse')).toBe('First response');
  });

  it('is the work of NEXUS when no person did it', () => {
    expect(actorName(null)).toBe('NEXUS');
    expect(actorName({ id: '1', displayName: 'Priya Nair' })).toBe('Priya Nair');
  });
});
