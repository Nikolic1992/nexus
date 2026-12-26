import { formatDateTime, formatRelative } from '@/lib/format';

/** Shows how long ago something happened, and the exact time to whoever points at it. */
export function Timestamp({ value, className }: { value: string; className?: string }) {
  return (
    <time dateTime={value} title={formatDateTime(value)} className={className}>
      {formatRelative(value)}
    </time>
  );
}
