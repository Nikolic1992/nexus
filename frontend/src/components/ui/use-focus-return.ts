import { useRef } from 'react';

/**
 * Returns the focus to where it was before a dialog opened. Radix does that only for a trigger inside the
 * dialog's root. Here the button is always elsewhere, and without this the keyboard would start at the top.
 */
export function useFocusReturn() {
  const opener = useRef<Element>(null);

  return {
    remember: () => {
      opener.current = document.activeElement;
    },
    restore: (event: Event) => {
      if (event.defaultPrevented) return;
      event.preventDefault();
      // What was deleted has taken its button along.
      const target = opener.current?.isConnected ? opener.current : document.getElementById('main');
      if (target instanceof HTMLElement) target.focus({ preventScroll: target.id === 'main' });
    },
  };
}
