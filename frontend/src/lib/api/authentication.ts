interface AuthenticationHooks {
  /** Obtains a new access token, or null when the session is over. Rejects when the server is unreachable. */
  renew: () => Promise<string | null>;
  /** Called when a request was refused and no new token could be obtained. */
  onSessionEnded: () => void;
}

// In memory only: a script injected into the page must not find a token that outlives the tab (ADR 0004).
let accessToken: string | null = null;
let hooks: AuthenticationHooks | null = null;

/** Set once at start-up by features/auth, so that this layer does not depend on a feature. */
export function connectAuthentication(next: AuthenticationHooks): void {
  hooks = next;
}

export function getAccessToken(): string | null {
  return accessToken;
}

export function setAccessToken(token: string | null): void {
  accessToken = token;
}

/** Returns a token newer than the one that was refused, renewing only if no other request already has. */
export async function replaceAccessToken(refused: string | null): Promise<string | null> {
  if (accessToken !== null && accessToken !== refused) return accessToken;
  return hooks ? hooks.renew() : null;
}

export function reportSessionEnded(): void {
  hooks?.onSessionEnded();
}
