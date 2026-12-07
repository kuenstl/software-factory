import { isHttpError } from '@sveltejs/kit';
import { describe, expect, it } from 'vitest';
import { ApiError, UNREACHABLE } from './api';
import { loadOrFail } from './load';

/** The error a load function threw. */
async function thrown(read: () => Promise<unknown>): Promise<unknown> {
  try {
    await loadOrFail(read);
  } catch (e) {
    return e;
  }

  throw new Error('loadOrFail did not throw');
}

describe('loadOrFail', () => {
  it('loadOrFail_WhenTheApiRefuses_ShouldBeTheErrorPageWithTheReason', async () => {
    const e = await thrown(async () => Promise.reject(new ApiError(404, 'No ticket ACME-9.')));

    expect(isHttpError(e) && [e.status, e.body.message]).toEqual([404, 'No ticket ACME-9.']);
  });

  it('loadOrFail_WhenTheBackendCannotBeReached_ShouldSaySoWith503', async () => {
    const e = await thrown(async () => Promise.reject(new TypeError('Failed to fetch')));

    expect(isHttpError(e) && [e.status, e.body.message]).toEqual([503, UNREACHABLE]);
  });
});
