import { useSearchParams } from 'react-router';
import { type ListSearch, readListSearch, writeListSearch } from './list-search';

/** The list's state lives in the address, so a view can be shared and Back returns to it. */
export function useListSearch() {
  const [params, setParams] = useSearchParams();

  function change(changes: Partial<ListSearch>, options?: { replace: boolean }) {
    // Any other filter or order starts again from the first page.
    setParams((current) => writeListSearch({ ...readListSearch(current), page: 1, ...changes }), options);
  }

  return [readListSearch(params), change] as const;
}
