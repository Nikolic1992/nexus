import { format, formatDistanceToNowStrict, isSameYear, parseISO } from 'date-fns';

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

/** Days as the API writes them, "2027-01-31": "31 Jan 2027", or "28 Dec 2026 – 3 Jan 2027". */
export function formatDays(from: string, to: string = from): string {
  // parseISO, because new Date() would read a day as midnight in London.
  const [first, last] = [parseISO(from), parseISO(to)];
  if (from === to) return format(first, 'd MMM yyyy');
  return `${format(first, isSameYear(first, last) ? 'd MMM' : 'd MMM yyyy')} – ${format(last, 'd MMM yyyy')}`;
}

/** Working time, which has no days, because a working day can have any length: "45 min" or "13 h 30 min". */
export function formatWorkingTime(minutes: number): string {
  const [hours, rest] = [Math.floor(minutes / 60), minutes % 60];
  return [hours > 0 && `${hours} h`, (rest > 0 || hours === 0) && `${rest} min`].filter(Boolean).join(' ');
}

/** The same for time on the wall clock, in milliseconds: "12 min", "3 h 5 min", "2 days 4 h". */
export function formatTimeLeft(milliseconds: number): string {
  const minutes = Math.floor(milliseconds / 60_000);
  if (minutes < 48 * 60) return minutes === 0 ? '< 1 min' : formatWorkingTime(minutes);

  const [days, hours] = [Math.floor(minutes / (24 * 60)), Math.floor((minutes % (24 * 60)) / 60)];
  return days < 7 && hours > 0 ? `${days} days ${hours} h` : `${days} days`;
}

/** The unit in which a length of time is easiest to grasp. */
export function durationUnit(minutes: number): { name: 'minutes' | 'hours' | 'days'; minutes: number } {
  if (minutes < 90) return { name: 'minutes', minutes: 1 };
  return minutes < 48 * 60 ? { name: 'hours', minutes: 60 } : { name: 'days', minutes: 24 * 60 };
}

/** "45 minutes", "3.4 hours" or "12 days". */
export function formatDuration(minutes: number): string {
  const unit = durationUnit(minutes);
  const amount = minutes / unit.minutes;
  const text = unit.name === 'minutes' || amount >= 10 ? String(Math.round(amount)) : amount.toFixed(1);
  return `${text.replace(/\.0$/, '')} ${text === '1' ? unit.name.slice(0, -1) : unit.name}`;
}
