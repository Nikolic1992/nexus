import { useSyncExternalStore } from 'react';

const TICK = 15_000;

const listeners = new Set<() => void>();
let now = Date.now();
let timer: number | undefined;

function subscribe(listener: () => void) {
  if (listeners.size === 0) {
    now = Date.now();
    timer = window.setInterval(() => {
      now = Date.now();
      for (const notify of listeners) notify();
    }, TICK);
  }
  listeners.add(listener);

  return () => {
    listeners.delete(listener);
    if (listeners.size === 0) window.clearInterval(timer);
  };
}

/** The present, kept up to date for countdowns. All of them share one timer and change together. */
export function useNow(): number {
  return useSyncExternalStore(subscribe, () => now);
}
