import { useSyncExternalStore } from 'react';
import { readPreference, writePreference } from './storage';

export const themePreferences = ['light', 'dark', 'system'] as const;
export type ThemePreference = (typeof themePreferences)[number];

const STORAGE_KEY = 'nexus.theme';
const listeners = new Set<() => void>();
const systemDark = window.matchMedia('(prefers-color-scheme: dark)');

let preference = parse(readPreference(STORAGE_KEY));

function parse(value: string | null): ThemePreference {
  return themePreferences.find((option) => option === value) ?? 'system';
}

function apply() {
  const dark = preference === 'dark' || (preference === 'system' && systemDark.matches);
  document.documentElement.classList.toggle('dark', dark);
}

systemDark.addEventListener('change', apply);

export function setThemePreference(next: ThemePreference) {
  preference = next;
  writePreference(STORAGE_KEY, next);
  apply();
  listeners.forEach((listener) => {
    listener();
  });
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function useThemePreference(): ThemePreference {
  return useSyncExternalStore(subscribe, () => preference);
}
