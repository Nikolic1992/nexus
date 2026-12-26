import { describe, expect, it } from 'vitest';
import { readReturnPath, signInPathFrom } from './return-path';

describe('return path', () => {
  it('survives the round trip through the sign-in address', () => {
    const address = signInPathFrom({ pathname: '/tickets', search: '?status=Open&page=2' });

    expect(readReturnPath(new URL(address, 'http://x').search)).toBe('/tickets?status=Open&page=2');
  });

  it.each([
    'https://evil.example',
    '//evil.example',
    '/\\evil.example',
    '/\t/evil.example',
    'javascript:alert(1)',
    'evil',
    '',
  ])('never leads to another site: %j', (next) => {
    expect(readReturnPath(`?${new URLSearchParams({ next }).toString()}`)).toBe('/');
  });
});
