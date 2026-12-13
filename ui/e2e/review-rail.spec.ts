import { expect, test } from './fixtures.ts';

// The review board's rail (REQ-026 AC14, ADR-28zk): every open pull request stays reachable beside a long
// file tree, and the chosen one is in view. The board is given on its way to the page: the demo opens fewer.

const paths = [
  'src/Acme.Thermostat/Thermostat.cs',
  'src/Acme.Thermostat/Boost.cs',
  'src/Acme.Thermostat/Schedule.cs',
  'tests/Acme.Thermostat.Tests/Features/boost.feature',
  'tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs',
  'tests/Acme.Thermostat.Tests/ThermostatTests.cs',
  'docs/boost.md',
  'README.md'
];

function pullRequest(id: number, ticket: string, title: string) {
  const hunks = paths.map((filePath) => ({
    filePath,
    tier: 'Low',
    tierSource: 'zone',
    signals: [],
    categories: [],
    contextName: '',
    diff: '@@ -1 +1,3 @@\n+one\n+two\n+three',
    context: '',
    specSection: ''
  }));
  return {
    pullRequestId: id,
    title: `${ticket}: ${title}`,
    fromBranch: `factory/${ticket}`,
    toBranch: 'main',
    review: { reviewedAt: '2026-12-12T00:00:00Z', droppedFindings: 0, hunks },
    findings: [],
    ticketKey: ticket,
    promptVersion: 'v3',
    night: '2026-12-12',
    changeNotes: null,
    fix: null
  };
}

const board = [
  pullRequest(29, 'ACME-122', 'Boost the thermostat for 30 minutes of extra warmth'),
  pullRequest(28, 'ACME-121', 'Show the outside temperature next to the target'),
  pullRequest(21, 'ACME-116', 'Schedule per weekday with a holiday override'),
  pullRequest(19, 'ACME-112', 'Frost protection below five degrees'),
  pullRequest(17, 'ACME-109', 'Child lock on the front panel buttons')
];

test('ReviewRail_WhenTheFileTreeIsLong_ShouldKeepEveryPullRequestReachableAndTheChosenOneInView', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 768 });
  await page.route('**/api/review', (route) => route.fulfill({ json: board }));
  await page.route('**/api/review/pull-requests/*/main', (route) =>
    route.fulfill({ json: { state: 'UpToDate', mainCommit: 'abc', commitsBehind: 0, conflicts: [], reason: null } })
  );
  await page.goto('/review?pr=17');

  const list = page.locator('.pr-list');
  const chosen = list.locator('a[aria-current="page"]');
  await expect(chosen).toContainText('#17');
  await expect(chosen).toBeInViewport({ ratio: 0.95 });

  // The list scrolls on its own when it is cut, so the user can reach every row.
  const { scrollHeight, clientHeight, overflowY } = await list.evaluate((e) => ({
    scrollHeight: e.scrollHeight,
    clientHeight: e.clientHeight,
    overflowY: getComputedStyle(e).overflowY
  }));
  if (scrollHeight > clientHeight) expect(overflowY).toBe('auto');

  // Choosing the first pull request brings its row into view without moving the window.
  await list.evaluate((e) => (e.scrollTop = 0));
  await list.locator('a[href$="?pr=29"]').click();
  await expect(chosen).toContainText('#29');
  await expect(chosen).toBeInViewport({ ratio: 0.95 });
});
