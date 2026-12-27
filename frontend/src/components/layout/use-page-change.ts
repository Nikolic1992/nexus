import { type RefObject, useEffect, useLayoutEffect, useRef } from 'react';
import { NavigationType, useLocation, useNavigationType } from 'react-router';

/**
 * What a browser does by itself when it loads a page, for an application that only changes its contents: a new
 * page starts at the top, going back returns to where somebody was, and the keyboard continues on the page.
 *
 * React Router's own ScrollRestoration follows the window. Here the main area scrolls, and gets this ref.
 */
export function usePageChange(): RefObject<HTMLElement | null> {
  const main = useRef<HTMLElement>(null);
  const { key, pathname } = useLocation();
  const isReturning = useNavigationType() === NavigationType.Pop;
  const positions = useRef(new Map<string, number>());
  const shownKey = useRef(key);
  const shownPath = useRef(pathname);

  useLayoutEffect(() => {
    const isNewPage = shownPath.current !== pathname;
    shownKey.current = key;
    shownPath.current = pathname;
    // A filter or a tab changes the address as well, and leaves the page where it is.
    if (!isNewPage || !main.current) return;

    main.current.scrollTop = isReturning ? (positions.current.get(key) ?? 0) : 0;
  }, [key, pathname, isReturning]);

  useEffect(() => {
    // The link that led here is often gone with its page. Without this, the next Tab would start at the logo.
    if (document.activeElement === document.body) main.current?.focus({ preventScroll: true });
  }, [pathname]);

  useEffect(() => {
    const element = main.current;
    if (!element) return;

    function remember() {
      if (element) positions.current.set(shownKey.current, element.scrollTop);
    }

    element.addEventListener('scroll', remember, { passive: true });
    return () => {
      element.removeEventListener('scroll', remember);
    };
  }, []);

  return main;
}
