import { z } from '@/lib/zod';

/** RFC 9457 body returned by every failing NEXUS endpoint. */
const problemDetailsSchema = z.object({
  title: z.string().optional(),
  detail: z.string().nullish(),
  code: z.string().optional(),
  traceId: z.string().optional(),
  errors: z.record(z.string(), z.array(z.string())).optional(),
});

type ProblemDetails = z.infer<typeof problemDetailsSchema>;

/** The server answered with a failure status. */
export class ApiError extends Error {
  readonly status: number;
  /** Stable machine-readable reason, for example "concurrency.conflict". */
  readonly code: string | undefined;
  readonly detail: string | undefined;
  readonly traceId: string | undefined;
  /** Validation messages keyed by request field. */
  readonly fieldErrors: Readonly<Record<string, string[]>>;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.title ?? `The server responded with status ${status}`);
    this.name = 'ApiError';
    this.status = status;
    this.code = problem.code;
    this.detail = problem.detail ?? undefined;
    this.traceId = problem.traceId;
    this.fieldErrors = problem.errors ?? {};
  }

  static async fromResponse(response: Response): Promise<ApiError> {
    // Proxies and gateways answer with HTML or nothing at all, so the body is optional information.
    const body: unknown = await response.json().catch(() => undefined);
    const problem = problemDetailsSchema.safeParse(body);
    return new ApiError(response.status, problem.success ? problem.data : {});
  }
}

/** No response arrived: offline, DNS failure, connection refused. */
export class NetworkError extends Error {
  constructor(cause: unknown) {
    super('NEXUS could not be reached', { cause });
    this.name = 'NetworkError';
  }
}

/** The server answered successfully with a body this version of the app does not understand. */
export class ContractError extends Error {
  constructor(path: string, cause: unknown) {
    super(`Unexpected response from ${path}`, { cause });
    this.name = 'ContractError';
  }
}

export interface ErrorDescription {
  title: string;
  detail: string;
  traceId?: string;
}

/** Wording for error states and toasts, so every screen explains failures the same way. */
export function describeError(error: unknown): ErrorDescription {
  if (error instanceof NetworkError) {
    return { title: error.message, detail: 'Check your connection, then try again.' };
  }

  if (error instanceof ApiError) {
    // Without a problem body the failure came from in front of the API, not from it.
    return {
      title: error.status >= 500 && !error.code ? 'NEXUS is not responding' : error.message,
      detail: error.detail ?? 'Try again in a moment.',
      traceId: error.traceId,
    };
  }

  if (error instanceof ContractError) {
    return {
      title: 'This page is out of date',
      detail: 'Reload to get the latest version of NEXUS.',
    };
  }

  return { title: 'Something went wrong', detail: 'Reload the page and try again.' };
}
