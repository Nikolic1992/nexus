import { describe, expect, it } from 'vitest';
import { ApiError, NetworkError } from '@/lib/api';
import { shouldRetry } from './query-client';

describe('shouldRetry', () => {
  it.each([400, 401, 403, 404, 409, 422])('does not repeat a %i answer', (status) => {
    expect(shouldRetry(0, new ApiError(status, {}))).toBe(false);
  });

  it.each([429, 500, 503])('repeats a %i answer', (status) => {
    expect(shouldRetry(0, new ApiError(status, {}))).toBe(true);
  });

  it('repeats network failures twice, then gives up', () => {
    const error = new NetworkError(undefined);

    expect([0, 1, 2].map((count) => shouldRetry(count, error))).toEqual([true, true, false]);
  });
});
