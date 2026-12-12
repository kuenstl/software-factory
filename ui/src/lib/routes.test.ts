import { describe, expect, it } from 'vitest';
import { isCurrent, pageHref, sectionName, stagePage } from './routes';

describe('pageHref', () => {
  it('pageHref_WhenServedAtTheRoot_ShouldLinkThePageAtItsRoute', () => {
    expect(pageHref('health', '')).toBe('/health');
    expect(pageHref('', '')).toBe('/');
    expect(pageHref('refinement/ACME-101', '')).toBe('/refinement/ACME-101');
    expect(pageHref('/stations', '')).toBe('/stations');
  });

  it('pageHref_WhenServedUnderABasePath_ShouldStayUnderIt', () => {
    expect(pageHref('implementation', '/app')).toBe('/app/implementation');
    expect(pageHref('', '/app')).toBe('/app/');
  });
});

describe('isCurrent', () => {
  it('isCurrent_WhenOnTheOverview_ShouldMatchOnlyTheOverview', () => {
    expect(isCurrent('', '/', '')).toBe(true);
    expect(isCurrent('', '/audit', '')).toBe(false);
  });

  it('isCurrent_WhenOnASubPage_ShouldMatchItsSection', () => {
    expect(isCurrent('plan', '/plan/ACME-101', '')).toBe(true);
    expect(isCurrent('plan', '/plans', '')).toBe(false);
  });

  it('isCurrent_WhenServedUnderABasePath_ShouldIgnoreIt', () => {
    expect(isCurrent('', '/app', '/app')).toBe(true);
    expect(isCurrent('audit', '/app/audit', '/app')).toBe(true);
  });
});

describe('stagePage', () => {
  it('stagePage_WhenGivenTheApisStageNumbers_ShouldNameTheirPages', () => {
    expect([1, 2, 3, 4].map(stagePage)).toEqual(['refinement', 'plan', 'implementation', 'review']);
  });

  it('stagePage_WhenTheStageIsUnknown_ShouldBeTheOverview', () => {
    expect(stagePage(9)).toBe('');
  });
});

describe('sectionName', () => {
  it('sectionName_WhenTheNavigationHasTheStages_ShouldUseTheirNames', () => {
    const stages = [{ stage: 2, name: 'Planning' }, { stage: 3, name: 'Build' }];
    expect(sectionName('plan', stages)).toBe('Planning');
    expect(sectionName('implementation', stages)).toBe('Build');
  });

  it('sectionName_WhenTheStagesAreMissing_ShouldUseTheListPagesTitle', () => {
    expect(['refinement', 'plan', 'implementation', 'review'].map((s) => sectionName(s))).toEqual(['Refine', 'Plan', 'Implementation', 'Review']);
  });
});
