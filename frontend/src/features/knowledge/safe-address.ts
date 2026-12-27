/**
 * Decides where a link in an article may lead: to a website, an email address or a page of NEXUS. Everything
 * else is no link at all, above all "javascript:", which would run with the reader's session.
 */
export function safeAddress(address: string): { href: string; isInternal: boolean } | undefined {
  // The browser's own reading decides, not ours: it ignores a tab within "java script:" and takes "/\\" for "//".
  const { origin } = window.location;
  const url = URL.canParse(address, origin) ? new URL(address, origin) : undefined;
  if (!url) return undefined;

  if (address.startsWith('/')) {
    return url.origin === origin
      ? { href: `${url.pathname}${url.search}${url.hash}`, isInternal: true }
      : undefined;
  }
  return /^(https?:\/\/|mailto:)/i.test(address) && ['http:', 'https:', 'mailto:'].includes(url.protocol)
    ? { href: url.href, isInternal: false }
    : undefined;
}
