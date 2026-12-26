import { format, formatDistanceToNowStrict } from 'date-fns';

export function formatDateTime(value: string): string {
  return format(value, 'd MMM yyyy, HH:mm');
}

/** "just now", "3 hours ago" or "in 2 days". */
export function formatRelative(value: string): string {
  // Counting seconds looks precise but is already wrong when it is read.
  if (Math.abs(Date.now() - new Date(value).getTime()) < 60_000) return 'just now';
  return formatDistanceToNowStrict(value, { addSuffix: true });
}

/** The value a datetime-local input expects, in the user's own time zone. */
export function toDateTimeInput(value: string | null): string {
  return value === null ? '' : format(value, "yyyy-MM-dd'T'HH:mm");
}

/** The opposite of toDateTimeInput. An empty input means "no date". */
export function fromDateTimeInput(value: string): string | null {
  return value === '' ? null : new Date(value).toISOString();
}

export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  const kilobytes = bytes / 1024;
  return kilobytes < 1024 ? `${Math.round(kilobytes)} KB` : `${(kilobytes / 1024).toFixed(1)} MB`;
}
