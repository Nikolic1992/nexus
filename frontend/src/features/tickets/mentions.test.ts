import { describe, expect, it } from 'vitest';
import { mentionAt, mentionedIn } from './mentions';

describe('A mention that is being written', () => {
  it.each([
    ['@', { start: 0, search: '' }],
    ['Ask @Pri', { start: 4, search: 'Pri' }],
    ['Ask @Priya Na', { start: 4, search: 'Priya Na' }],
    ['Ask\n@Ana', { start: 4, search: 'Ana' }],
    ['@Ana Marković', { start: 0, search: 'Ana Marković' }],
    ['write to hannah@nexus', undefined],
    ['Ask @Priya Nair about it', undefined],
    ['Nobody', undefined],
  ])('is found in %j', (text, found) => {
    expect(mentionAt(text, text.length)).toEqual(found);
  });

  it('is what stands before the cursor', () => {
    expect(mentionAt('Ask @Pri about it', 8)).toEqual({ start: 4, search: 'Pri' });
  });
});

describe('Those who are mentioned', () => {
  const priya = { id: '1', displayName: 'Priya Nair' };
  const tomas = { id: '2', displayName: 'Tomas Novak' };

  it('are those whose name is still there, once each', () => {
    expect(mentionedIn('@Priya Nair, @Priya Nair and @Tomas', [priya, tomas, priya])).toEqual(['1']);
  });
});
