import type { z } from 'zod';
import { getAccessToken, replaceAccessToken, reportSessionEnded } from './authentication';
import { ApiError, ContractError, NetworkError } from './errors';

const BASE_URL = '/api/v1';

type QueryValue = string | number | boolean | undefined;

interface ApiRequestOptions<TSchema extends z.ZodType> {
  /** Validates the response and determines the return type. */
  schema: TSchema;
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  query?: Readonly<Record<string, QueryValue | readonly string[]>>;
  body?: unknown;
  signal?: AbortSignal;
  /** For the endpoints that open or close a session: sends no token and takes a 401 at face value. */
  anonymous?: boolean;
}

/**
 * The only place that calls fetch. Resolves with a validated body, or rejects with ApiError,
 * NetworkError, ContractError, or the AbortError of a cancelled request.
 */
export async function apiRequest<TSchema extends z.ZodType>(
  path: `/${string}`,
  { schema, method = 'GET', query, body, signal, anonymous = false }: ApiRequestOptions<TSchema>,
): Promise<z.output<TSchema>> {
  const attempt = (token: string | null) =>
    send(`${BASE_URL}${path}${toQueryString(query)}`, {
      method,
      signal,
      headers: {
        Accept: 'application/json',
        ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
        ...(token === null ? {} : { Authorization: `Bearer ${token}` }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    });

  const response = anonymous ? await attempt(null) : await sendAuthenticated(attempt);

  if (!response.ok) {
    throw await ApiError.fromResponse(response);
  }

  const payload: unknown = response.status === 204 ? undefined : await response.json().catch(() => undefined);
  const result = schema.safeParse(payload);

  if (!result.success) {
    throw new ContractError(path, result.error);
  }

  return result.data;
}

/**
 * Renews the token and repeats the request once. Repeating is safe even for writes, because a 401 means
 * the server did nothing. There is no second attempt, so this cannot loop.
 */
async function sendAuthenticated(attempt: (token: string | null) => Promise<Response>): Promise<Response> {
  const token = getAccessToken();
  const response = await attempt(token);
  if (response.status !== 401) return response;

  const replacement = await replaceAccessToken(token);
  const repeated = replacement === null ? response : await attempt(replacement);

  if (repeated.status === 401) {
    reportSessionEnded();
  }

  return repeated;
}

async function send(url: string, init: RequestInit): Promise<Response> {
  try {
    return await fetch(url, init);
  } catch (error) {
    // TanStack Query cancels requests by aborting them; that is not a failure to report.
    if (init.signal?.aborted) {
      throw error;
    }
    throw new NetworkError(error);
  }
}

function toQueryString(query: ApiRequestOptions<z.ZodType>['query']): string {
  const params = new URLSearchParams();

  for (const [key, value] of Object.entries(query ?? {})) {
    if (value === undefined) continue;
    for (const item of Array.isArray(value) ? value : [value]) {
      params.append(key, String(item));
    }
  }

  const text = params.toString();
  return text ? `?${text}` : '';
}
