import { expect, test } from './fixtures.ts';

// The review list and each pull request's own page (REQ-026 AC14, ADR-jy5y). The board is given on its way
// to the page: the demo opens fewer pull requests.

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

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 768 });
  await page.route('**/api/review', (route) => route.fulfill({ json: board }));
  await page.route('**/api/review/pull-requests/*/main', (route) =>
    route.fulfill({ json: { state: 'UpToDate', mainCommit: 'abc', commitsBehind: 0, conflicts: [], reason: null } })
  );
});

test('ReviewList_WhenAPullRequestIsChosen_ShouldOpenItsOwnPageWithTheFileTreeInTheRail', async ({ page }) => {
  await page.goto('/review');
  const rows = page.locator('.review-list .pr-row');
  await expect(rows).toHaveCount(board.length);
  await expect(page.locator('section.review')).toHaveCount(0);
  await expect(rows.last()).toContainText('factory/ACME-109 → main');

  await rows.filter({ hasText: '#21' }).click();

  await expect(page).toHaveURL(/\/review\/21$/);
  await expect(page.getByRole('heading', { level: 1, name: /#21 ACME-116/ })).toBeVisible();
  // The rail holds the file tree only, every file of the pull request.
  await expect(page.locator('.review-rail .pr-list')).toHaveCount(0);
  await expect(page.locator('.review-rail .files .file-row')).toHaveCount(paths.length);
  // The neighbours in the list's order, and the way back.
  const neighbours = page.getByRole('navigation', { name: 'Other pull requests' });
  await expect(neighbours.getByRole('link', { name: /Previous #28/ })).toHaveAttribute('href', '/review/28');
  await neighbours.getByRole('link', { name: /Next #19/ }).click();
  await expect(page).toHaveURL(/\/review\/19$/);
  await page.getByRole('navigation', { name: 'Breadcrumb' }).getByRole('link', { name: 'Review' }).click();
  await expect(page).toHaveURL(/\/review$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Review' })).toBeVisible();
});

test('ReviewList_WhenAnOlderAddressNamesAPullRequest_ShouldOpenItsPage', async ({ page }) => {
  await page.goto('/review?pr=17');
  await expect(page).toHaveURL(/\/review\/17$/);
  await expect(page.getByRole('heading', { level: 1, name: /#17 ACME-109/ })).toBeVisible();

  await page.goto('/review#pr-28');
  await expect(page).toHaveURL(/\/review\/28$/);
  await expect(page.getByRole('heading', { level: 1, name: /#28 ACME-121/ })).toBeVisible();
});

test('ReviewPage_WhenThePullRequestIsNotOpen_ShouldSaySo', async ({ page }) => {
  await page.goto('/review/99');
  await expect(page.getByText('Pull request #99 is not an open factory pull request.')).toBeVisible();
});
