import { describe, expect, it } from 'vitest';
import { z } from 'zod';
import { stubFetch } from '@/test/render-app';
import { apiRequest, ApiError, ContractError, NetworkError } from '.';

const schema = z.object({ id: z.number() });

async function failureOf(promise: Promise<unknown>): Promise<unknown> {
  return promise.then(
    () => expect.fail('Expected the request to fail'),
    (error: unknown) => error,
  );
}

describe('apiRequest', () => {
  it('returns the validated body and strips fields outside the contract', async () => {
    stubFetch(() => Response.json({ id: 7, internal: true }));

    await expect(apiRequest('/things/7', { schema })).resolves.toEqual({ id: 7 });
  });

  it('builds the query string, repeating arrays and omitting undefined', async () => {
    const fetchStub = stubFetch(() => Response.json({ id: 1 }));

    await apiRequest('/things', {
      schema,
      query: { search: 'a&b', status: ['Open', 'New'], team: undefined },
    });

    expect(fetchStub.mock.calls[0]?.[0]).toBe('/api/v1/things?search=a%26b&status=Open&status=New');
  });

  it('exposes problem details, including field errors', async () => {
    stubFetch(() =>
      Response.json(
        { title: 'Validation failed', code: 'validation', traceId: 'abc', errors: { subject: ['Required'] } },
        { status: 400 },
      ),
    );

    const error = await failureOf(apiRequest('/things', { schema, method: 'POST', body: {} }));

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({
      status: 400,
      code: 'validation',
      traceId: 'abc',
      fieldErrors: { subject: ['Required'] },
    });
  });

  it('survives failures whose body is not JSON', async () => {
    stubFetch(() => new Response('<html>Bad gateway</html>', { status: 502 }));

    expect(await failureOf(apiRequest('/things', { schema }))).toMatchObject({
      name: 'ApiError',
      status: 502,
    });
  });

  it('separates contract drift from network failure', async () => {
    stubFetch(() => Response.json({ id: 'seven' }));
    expect(await failureOf(apiRequest('/things', { schema }))).toBeInstanceOf(ContractError);

    stubFetch(() => {
      throw new TypeError('Failed to fetch');
    });
    expect(await failureOf(apiRequest('/things', { schema }))).toBeInstanceOf(NetworkError);
  });

  it('lets cancellation through instead of reporting a network failure', async () => {
    const controller = new AbortController();
    stubFetch((_, init) => {
      controller.abort();
      init.signal?.throwIfAborted();
      return Response.json({ id: 1 });
    });

    const error = await failureOf(apiRequest('/things', { schema, signal: controller.signal }));

    expect(error).toMatchObject({ name: 'AbortError' });
  });
});
