/** localStorage throws when the browser blocks it. Preferences are optional, so fall back quietly. */
export function readPreference(key: string): string | null {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

export function writePreference(key: string, value: string): void {
  try {
    localStorage.setItem(key, value);
  } catch {
    // The preference still applies until the page is reloaded.
  }
}
