import { useNotice } from '../notice';

export function Notice() {
  const notice = useNotice();

  return notice === undefined ? null : (
    <p role="status" className="mb-4 rounded-md bg-tone-info-surface px-3 py-2 text-sm text-tone-info">
      {notice}
    </p>
  );
}
