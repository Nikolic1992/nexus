import { useEffect, useState } from 'react';

/** Reads out the title of each new page. A browser does that only when it loads one. */
export function PageAnnouncer() {
  const [title, setTitle] = useState('');

  useEffect(() => {
    const observer = new MutationObserver(() => {
      // For a moment between two pages there is none.
      if (document.title) setTitle(document.title);
    });
    observer.observe(document.head, { childList: true, characterData: true, subtree: true });
    return () => {
      observer.disconnect();
    };
  }, []);

  return (
    <p role="status" className="sr-only">
      {title}
    </p>
  );
}
