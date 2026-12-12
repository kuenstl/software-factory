import { describe, expect, it } from 'vitest';
import { fromQuery } from './load';

describe('fromQuery', () => {
  it('fromQuery_WhenTheAddressHasNoFrom_ShouldBeEmpty', () => {
    expect(fromQuery(new URL('http://localhost/implementation'))).toBe('');
  });

  it('fromQuery_WhenTheAddressReachesBackToAnId_ShouldPassItOn', () => {
    expect(fromQuery(new URL('http://localhost/audit?from=42'))).toBe('?from=42');
  });

  it('fromQuery_WhenFromIsNotAWholeNumber_ShouldBeEmpty', () => {
    expect(fromQuery(new URL('http://localhost/audit?from=42%26limit=1'))).toBe('');
    expect(fromQuery(new URL('http://localhost/audit?from=-1'))).toBe('');
  });
});
