import '@testing-library/jest-dom/vitest';
import { cleanup, configure } from '@testing-library/react';
import { afterEach, vi } from 'vitest';

// Only ends a wait for something that never comes. Drawing a whole page takes seconds on a busy machine.
configure({ asyncUtilTimeout: 10_000 });

// jsdom has no layout engine, so it implements neither media queries nor observing sizes.
Object.defineProperty(window, 'matchMedia', {
  writable: true,
  value: (query: string) => ({
    matches: false,
    media: query,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
  }),
});

// Defined like this because Vitest removes globals set with stubGlobal before every test.
Object.defineProperty(window, 'ResizeObserver', {
  writable: true,
  value: class {
    observe = vi.fn();
    unobserve = vi.fn();
    disconnect = vi.fn();
  },
});

afterEach(() => {
  cleanup();
  localStorage.clear();
});
