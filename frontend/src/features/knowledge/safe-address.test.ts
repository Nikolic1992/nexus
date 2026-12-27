import { describe, expect, it } from 'vitest';
import { safeAddress } from './safe-address';

describe('The address of a link', () => {
  it.each([
    ['https://nexus.example/a?b=1#c', 'https://nexus.example/a?b=1#c', false],
    ['HTTP://nexus.example', 'http://nexus.example/', false],
    ['mailto:help@nexus.example', 'mailto:help@nexus.example', false],
    ['/tickets/new?a=1#b', '/tickets/new?a=1#b', true],
    // Stays on this site, however it is written.
    ['/a/../../knowledge', '/knowledge', true],
  ])('%s is followed', (address, href, isInternal) => {
    expect(safeAddress(address)).toEqual({ href, isInternal });
  });

  it.each([
    'javascript:alert(1)',
    'JaVaScRiPt:alert(1)',
    ' javascript:alert(1)',
    'java\tscript:alert(1)',
    '\u0001javascript:alert(1)',
    'javascript://nexus.example/%0Aalert(1)',
    'data:text/html,<script>alert(1)</script>',
    'vbscript:x',
    'blob:https://nexus.example/x',
    'file:///etc/passwd',
    '//evil.example',
    '/\\evil.example',
    '/\t/evil.example',
    '\\\\evil.example',
    'https:evil.example',
    'evil.example',
    '#here',
    'https://',
    '',
  ])('%j is no link', (address) => {
    expect(safeAddress(address)).toBeUndefined();
  });
});
