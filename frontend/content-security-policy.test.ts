import { describe, expect, it } from 'vitest';
import { contentSecurityPolicy } from './content-security-policy';

describe('The content security policy', () => {
  it('runs no script but the files of the application', () => {
    const scripts = contentSecurityPolicy.split('; ').find((directive) => directive.startsWith('script-src'));

    expect(scripts).toBe("script-src 'self'");
    expect(contentSecurityPolicy).toContain("default-src 'none'");
  });
});
