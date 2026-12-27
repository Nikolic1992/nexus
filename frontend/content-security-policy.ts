import type { Plugin } from 'vite';

/**
 * What a page of NEXUS may load and run (ADR 0004). Everything that is not named here is refused, above all
 * scripts written into the page, which is how an injected one would arrive.
 */
const policy = {
  'default-src': "'none'",
  'script-src': "'self'",
  // Dialogs and menus write a style element to keep the page behind them still, and its text differs with the
  // width of the scrollbar. A style cannot read the session, so this is the one thing that stays open.
  'style-src': "'self' 'unsafe-inline'",
  'font-src': "'self'",
  'img-src': "'self'",
  'connect-src': "'self'",
  // Forms are sent by scripts. If those fail to load, a password must not end up in the address.
  'form-action': "'none'",
  'base-uri': "'none'",
};

export const contentSecurityPolicy = Object.entries(policy)
  .map(([directive, sources]) => `${directive} ${sources}`)
  .join('; ');

/**
 * Writes the policy into the built page, so that it applies wherever that is served from. Development goes
 * without: hot reloading depends on inline scripts.
 *
 * A page cannot forbid by itself to be shown in a frame. That needs a header, like the others in
 * deploy/nginx.conf.
 */
export function contentSecurityPolicyPlugin(): Plugin {
  return {
    name: 'nexus:content-security-policy',
    apply: 'build',
    transformIndexHtml: () => [
      {
        tag: 'meta',
        attrs: { 'http-equiv': 'Content-Security-Policy', content: contentSecurityPolicy },
        injectTo: 'head-prepend',
      },
    ],
  };
}
