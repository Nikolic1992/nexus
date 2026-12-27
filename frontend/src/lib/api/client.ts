import type { z } from '@/lib/zod';
import { getAccessToken, replaceAccessToken, reportSessionEnded } from './authentication';
import { ApiError, ContractError, NetworkError } from './errors';

const BASE_URL = '/api/v1';

type QueryValue = string | number | boolean | undefined;

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  query?: Readonly<Record<string, QueryValue | readonly string[]>>;
  /** Sent as JSON, or as it is when it holds files. */
  body?: unknown;
  /** Lets the server recognise a repeated request, so that sending it twice creates one record. */
  idempotencyKey?: string;
  signal?: AbortSignal;
  /** For the endpoints that open or close a session: sends no token and takes a 401 at face value. */
  anonymous?: boolean;
}

interface ApiRequestOptions<TSchema extends z.ZodType> extends RequestOptions {
  /** Validates the response and determines the return type. */
  schema: TSchema;
}

/**
 * Resolves with a validated body, or rejects with ApiError, NetworkError, ContractError, or the
 * AbortError of a cancelled request.
 */
export async function apiRequest<TSchema extends z.ZodType>(
  path: `/${string}`,
  { schema, ...options }: ApiRequestOptions<TSchema>,
): Promise<z.output<TSchema>> {
  const response = await exchange(path, options);
  const payload: unknown = response.status === 204 ? undefined : await response.json().catch(() => undefined);
  const result = schema.safeParse(payload);

  if (!result.success) {
    throw new ContractError(path, result.error);
  }

  return result.data;
}

/**
 * Reads a file. A plain link cannot do this, because it would not carry the access token. The file is
 * complete when this resolves: a connection that ends early rejects with NetworkError.
 */
export async function apiDownload(
  path: `/${string}`,
  options: Pick<RequestOptions, 'method' | 'query' | 'body'> = {},
): Promise<{ content: Blob; fileName: string | undefined }> {
  const response = await exchange(path, options);

  try {
    return { content: await response.blob(), fileName: fileNameOf(response) };
  } catch (error) {
    throw new NetworkError(error);
  }
}

/** The plain form of the name only. The API uses no other for the files it makes up itself. */
function fileNameOf(response: Response): string | undefined {
  return /filename="?([\w.-]+)"?/.exec(response.headers.get('Content-Disposition') ?? '')?.[1];
}

/** The only place that calls fetch. Resolves with a successful response. */
async function exchange(
  path: string,
  { method = 'GET', query, body, idempotencyKey, signal, anonymous = false }: RequestOptions,
): Promise<Response> {
  // The browser has to write the Content-Type of a form itself, because it includes the boundary.
  const isForm = body instanceof FormData;
  const attempt = (token: string | null) =>
    send(`${BASE_URL}${path}${toQueryString(query)}`, {
      method,
      signal,
      headers: {
        Accept: 'application/json',
        ...(body === undefined || isForm ? {} : { 'Content-Type': 'application/json' }),
        ...(idempotencyKey === undefined ? {} : { 'Idempotency-Key': idempotencyKey }),
        ...(token === null ? {} : { Authorization: `Bearer ${token}` }),
      },
      body: body === undefined || isForm ? body : JSON.stringify(body),
    });

  const response = anonymous ? await attempt(null) : await sendAuthenticated(attempt);

  if (!response.ok) {
    throw await ApiError.fromResponse(response);
  }

  return response;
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

function toQueryString(query: RequestOptions['query']): string {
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
