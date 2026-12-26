export const SIGN_IN_PATH = '/sign-in';
const RETURN_PARAM = 'next';

/** The sign-in address that leads back to the given page afterwards. */
export function signInPathFrom({ pathname, search }: { pathname: string; search: string }): string {
  const target = `${pathname}${search}`;
  return target === '/'
    ? SIGN_IN_PATH
    : `${SIGN_IN_PATH}?${new URLSearchParams({ [RETURN_PARAM]: target }).toString()}`;
}

/**
 * Where to go after signing in. The value comes from the address bar, so anyone can write a link with
 * it. Resolving it as a browser would is the only reliable way to notice that "/\evil.example" leaves
 * the site.
 */
export function readReturnPath(search: string): string {
  const requested = new URLSearchParams(search).get(RETURN_PARAM);
  if (!requested?.startsWith('/')) return '/';

  const url = URL.parse(requested, window.location.origin);
  return url?.origin === window.location.origin ? `${url.pathname}${url.search}${url.hash}` : '/';
}
