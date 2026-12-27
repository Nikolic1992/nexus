import { describe, expect, it } from 'vitest';
import { orderColumns } from './column-layout';

describe('Order of columns', () => {
  const columns = ['subject', 'status', 'priority', 'due'];

  it('is the one of the program until somebody changes it', () => {
    expect(orderColumns(columns, [])).toEqual(columns);
  });

  it('keeps the first column in front, whatever was stored', () => {
    expect(orderColumns(columns, ['due', 'subject', 'priority', 'status'])).toEqual([
      'subject',
      'due',
      'priority',
      'status',
    ]);
  });

  it('forgets columns that are gone and finds a place for new ones', () => {
    expect(orderColumns(columns, ['due', 'colour', 'due', 'status'])).toEqual([
      'subject',
      'due',
      'priority',
      'status',
    ]);
  });
});
