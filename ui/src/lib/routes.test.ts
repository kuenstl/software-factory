import { describe, expect, it } from 'vitest';
import { isCurrent, pageHref, stagePage } from './routes';

describe('pageHref', () => {
  it('pageHref_WhenTheUiHasThePage_ShouldStayInsideTheUi', () => {
    expect(pageHref('health', '/ui')).toBe('/ui/health');
    expect(pageHref('morning-report', '/ui')).toBe('/ui/morning-report');
    expect(pageHref('', '/ui')).toBe('/ui/');
    expect(pageHref('refinement/ACME-101', '/ui')).toBe('/ui/refinement/ACME-101');
    expect(pageHref('runs', '/ui')).toBe('/ui/runs');
    expect(pageHref('review', '/ui')).toBe('/ui/review');
    expect(pageHref('stations', '/ui')).toBe('/ui/stations');
  });

  it('pageHref_WhenTheUiLacksThePage_ShouldLinkTheBlazorPage', () => {
    expect(pageHref('settings/agents', '/ui')).toBe('/settings/agents');
  });
});

describe('isCurrent', () => {
  it('isCurrent_WhenOnTheOverview_ShouldMatchOnlyTheOverview', () => {
    expect(isCurrent('', '/ui/', '/ui')).toBe(true);
    expect(isCurrent('', '/ui', '/ui')).toBe(true);
    expect(isCurrent('', '/ui/audit', '/ui')).toBe(false);
  });

  it('isCurrent_WhenOnASubPage_ShouldMatchItsSection', () => {
    expect(isCurrent('morning-report', '/ui/morning-report/2026-12-07', '/ui')).toBe(true);
    expect(isCurrent('morning-report', '/ui/morning-reports', '/ui')).toBe(false);
  });
});

describe('stagePage', () => {
  it('stagePage_WhenGivenTheApisStageNumbers_ShouldNameTheirPages', () => {
    expect([1, 2, 3, 4].map(stagePage)).toEqual(['refinement', 'runs', 'morning-report', 'review']);
  });

  it('stagePage_WhenTheStageIsUnknown_ShouldBeTheOverview', () => {
    expect(stagePage(9)).toBe('');
  });
});
