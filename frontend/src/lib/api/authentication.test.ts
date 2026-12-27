import { beforeEach, describe, expect, it, vi } from 'vitest';
import { z } from '@/lib/zod';
import { problem, stubFetch } from '@/test/render-app';
import { apiRequest, ApiError, connectAuthentication, NetworkError, setAccessToken } from '.';

const schema = z.object({ ok: z.boolean() });
const renew = vi.fn<() => Promise<string | null>>();
const onSessionEnded = vi.fn();

function tokenOf(init: RequestInit) {
  return new Headers(init.headers).get('Authorization');
}

/** Accepts only the given token. */
function apiAccepting(token: string) {
  return stubFetch((_, init) =>
    tokenOf(init) === `Bearer ${token}`
      ? Response.json({ ok: true })
      : problem(401, 'auth.unauthenticated', 'No'),
  );
}

describe('authenticated requests', () => {
  beforeEach(() => {
    renew.mockReset();
    onSessionEnded.mockReset();
    connectAuthentication({ renew, onSessionEnded });
    setAccessToken('old');
  });

  it('renews an expired token and repeats the request once', async () => {
    const fetchStub = apiAccepting('new');
    renew.mockResolvedValue('new');

    await expect(apiRequest('/things', { schema })).resolves.toEqual({ ok: true });

    expect(fetchStub).toHaveBeenCalledTimes(2);
    expect(onSessionEnded).not.toHaveBeenCalled();
  });

  it('stops after one repeat when the new token is refused as well', async () => {
    const fetchStub = apiAccepting('never');
    renew.mockResolvedValue('new');

    await expect(apiRequest('/things', { schema })).rejects.toBeInstanceOf(ApiError);

    expect(fetchStub).toHaveBeenCalledTimes(2);
    expect(renew).toHaveBeenCalledOnce();
    expect(onSessionEnded).toHaveBeenCalledOnce();
  });

  it('ends the session when no new token can be had', async () => {
    const fetchStub = apiAccepting('never');
    renew.mockResolvedValue(null);

    await expect(apiRequest('/things', { schema })).rejects.toMatchObject({ status: 401 });

    expect(fetchStub).toHaveBeenCalledOnce();
    expect(onSessionEnded).toHaveBeenCalledOnce();
  });

  it('does not sign the user out because the server is unreachable during renewal', async () => {
    apiAccepting('never');
    renew.mockRejectedValue(new NetworkError(undefined));

    await expect(apiRequest('/things', { schema })).rejects.toBeInstanceOf(NetworkError);

    expect(onSessionEnded).not.toHaveBeenCalled();
  });

  it('uses a token that another request has already renewed', async () => {
    stubFetch((_, init) => {
      if (tokenOf(init) === 'Bearer new') return Response.json({ ok: true });
      setAccessToken('new');
      return problem(401, 'auth.unauthenticated', 'No');
    });

    await expect(apiRequest('/things', { schema })).resolves.toEqual({ ok: true });

    expect(renew).not.toHaveBeenCalled();
  });

  it('leaves a 403 alone: the user is known, and simply not allowed', async () => {
    stubFetch(() => problem(403, 'auth.forbidden', 'No access'));

    await expect(apiRequest('/things', { schema })).rejects.toMatchObject({ status: 403 });

    expect(renew).not.toHaveBeenCalled();
    expect(onSessionEnded).not.toHaveBeenCalled();
  });

  it('sends no token to anonymous endpoints and takes their 401 at face value', async () => {
    const fetchStub = stubFetch(() => problem(401, 'auth.invalid_credentials', 'Wrong'));

    await expect(apiRequest('/auth/login', { schema, anonymous: true })).rejects.toMatchObject({
      status: 401,
    });

    expect(tokenOf(fetchStub.mock.calls[0]?.[1] ?? {})).toBeNull();
    expect(renew).not.toHaveBeenCalled();
  });
});
