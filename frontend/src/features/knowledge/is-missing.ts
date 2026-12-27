import { ApiError } from '@/lib/api';

/** An identifier that is not one at all is answered with 404 as well. */
export function isMissing(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404;
}
