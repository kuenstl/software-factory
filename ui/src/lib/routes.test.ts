import { describe, expect, it } from 'vitest';
import { isCurrent, pageHref, stagePage } from './routes';

describe('pageHref', () => {
  it('pageHref_WhenServedAtTheRoot_ShouldLinkThePageAtItsRoute', () => {
    expect(pageHref('health', '')).toBe('/health');
    expect(pageHref('', '')).toBe('/');
    expect(pageHref('refinement/ACME-101', '')).toBe('/refinement/ACME-101');
    expect(pageHref('/stations', '')).toBe('/stations');
  });

  it('pageHref_WhenServedUnderABasePath_ShouldStayUnderIt', () => {
    expect(pageHref('morning-report', '/app')).toBe('/app/morning-report');
    expect(pageHref('', '/app')).toBe('/app/');
  });
});

describe('isCurrent', () => {
  it('isCurrent_WhenOnTheOverview_ShouldMatchOnlyTheOverview', () => {
    expect(isCurrent('', '/', '')).toBe(true);
    expect(isCurrent('', '/audit', '')).toBe(false);
  });

  it('isCurrent_WhenOnASubPage_ShouldMatchItsSection', () => {
    expect(isCurrent('morning-report', '/morning-report/2026-12-07', '')).toBe(true);
    expect(isCurrent('morning-report', '/morning-reports', '')).toBe(false);
  });

  it('isCurrent_WhenServedUnderABasePath_ShouldIgnoreIt', () => {
    expect(isCurrent('', '/app', '/app')).toBe(true);
    expect(isCurrent('audit', '/app/audit', '/app')).toBe(true);
  });
});

describe('stagePage', () => {
  it('stagePage_WhenGivenTheApisStageNumbers_ShouldNameTheirPages', () => {
    expect([1, 2, 3, 4].map(stagePage)).toEqual(['refinement', 'plan', 'morning-report', 'review']);
  });

  it('stagePage_WhenTheStageIsUnknown_ShouldBeTheOverview', () => {
    expect(stagePage(9)).toBe('');
  });
});
