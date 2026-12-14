import { expect, test } from './fixtures.ts';

// Every page of the UI opens from the navigation against the demo backend (REQ-020 AC1, AC4, AC7).

test('Navigation_WhenEveryLinkIsFollowed_ShouldOpenEachPageOfTheUi', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('heading', { level: 1, name: 'Needs you' })).toBeVisible();
  await expect(page.getByText('Demo mode')).toBeVisible();

  const nav = page.getByRole('navigation', { name: 'Main' });
  const pages: [link: RegExp, heading: string][] = [
    [/^Refine/, 'Refine'],
    [/^Plan/, 'Plan'],
    [/^Implementation/, 'Implementation'],
    [/^Review/, 'Review'],
    [/^Metrics/, 'Metrics'],
    [/^Health & settings/, 'Health & settings'],
    [/^Audit log/, 'Audit log'],
    [/^Getting started/, 'Getting started'],
    [/^Needs you/, 'Needs you']
  ];
  for (const [link, heading] of pages) {
    await nav.getByRole('link', { name: link }).click();
    await expect(page.getByRole('heading', { level: 1, name: heading, exact: true })).toBeVisible();
    expect(new URL(page.url()).pathname).toMatch(/^\/[a-z-]*$/);
    await expect(nav.getByRole('link', { name: link })).toHaveClass(/active/);
  }
});

test('DeepLink_WhenARefinementIsOpenedDirectly_ShouldShowTheTicket', async ({ page }) => {
  // ACME-103: a ticket the demo day (demo-day.spec.ts) leaves alone.
  await page.goto('/refinement/ACME-103');
  await expect(page.getByRole('heading', { level: 1, name: 'Refine ACME-103' })).toBeVisible();
  await expect(page.locator('header .lead')).toHaveText('Warn when the battery is low');
});

test('Breadcrumb_WhenAPlanIsOpened_ShouldLeadBackToThePlanList', async ({ page }) => {
  // REQ-020 AC8: the way back to the list never needs the navigation.
  await page.goto('/plan/ACME-101');
  const crumbs = page.getByRole('navigation', { name: 'Breadcrumb' });
  await expect(crumbs).toContainText('ACME-101');
  await crumbs.getByRole('link', { name: 'Plan' }).click();
  await expect(page).toHaveURL(/\/plan$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Plan' })).toBeVisible();
});

test('Overview_WhenATicketIsOpened_ShouldGoToItsRefinement', async ({ page }) => {
  // REQ-016 AC2: the demo's unrefined tickets fold into one item that opens the Refine list.
  await page.goto('/');
  await page.getByRole('listitem').filter({ hasText: 'Not refined yet' }).getByRole('link', { name: 'Choose one' }).click();
  await expect(page).toHaveURL(/\/refinement$/);
  await page.getByRole('row').filter({ hasText: 'ACME-104' }).getByRole('link', { name: 'Refine' }).click();
  await expect(page).toHaveURL(/\/refinement\/ACME-104$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Refine ACME-104' })).toBeVisible();
});

test('Refusal_WhenTheTicketIsUnknown_ShouldShowTheReasonInsideTheFrame', async ({ page }) => {
  await page.goto('/refinement/NOPE-1');
  await expect(page.getByText('Ticket NOPE-1 is not synced from Jira')).toBeVisible();
  await expect(page.getByRole('navigation', { name: 'Main' })).toBeVisible();
});

test('StationTimes_WhenTheOldAddressIsOpened_ShouldShowThemOnTheMetricsPage', async ({ page }) => {
  // REQ-023 AC3, AC7: the station times are a section of the Metrics page.
  await page.goto('/stations');
  await expect(page).toHaveURL(/\/metrics#stations$/);
  await expect(page.getByRole('heading', { level: 2, name: 'Station times' })).toBeVisible();
  await expect(page.getByText("Where a ticket's time goes, from refinement to review")).toBeVisible();
});

test('Metrics_WhenOpened_ShouldSayTheNumbersAreForTheTeam', async ({ page }) => {
  // REQ-035 AC1: team numbers, every speed number with a quality partner.
  await page.goto('/metrics');
  await expect(page.getByRole('heading', { level: 1, name: 'Metrics' })).toBeVisible();
  await expect(page.locator('header .lead')).toContainText('never to rate a person');
});

test('Health_WhenOpened_ShouldShowConnectionsBudgetsAndConfiguration', async ({ page }) => {
  await page.goto('/health');
  // The implementation details (connector classes, executors) are not on the page (REQ-008 AC3).
  await expect(page.getByRole('heading', { level: 2, name: 'Wiring' })).toHaveCount(0);
  await expect(page.getByRole('heading', { level: 2, name: 'Factory configuration' })).toBeVisible();
  await expect(page.locator('#factory-config')).toContainText('Valid');
  // The demo Jira answers at start, so the last sync names its tickets (REQ-031 AC5).
  await expect(page.locator('#ticket-sync')).toContainText(/Tickets from Jira: \d+ tickets at /);
  // The connectivity checks run after the page opens and reach every demo fake (REQ-008 AC1).
  await expect(page.locator('#connections tr[data-system]')).toHaveCount(4);
  await expect(page.locator('#connections .state.bad')).toHaveCount(0);
  await expect(page.locator('#connections-checked')).toContainText('Checked at');
  // Demo mode uses no tokens, so there is nothing to replace (REQ-008 AC5).
  await expect(page.getByRole('heading', { level: 2, name: 'Tokens' })).toHaveCount(0);
  // Budgets in GitHub AI Credits; tokens only because the default budget sets them (ADR-2ksp).
  await expect(page.locator('#budgets thead')).toContainText('AI Credits');
  await expect(page.locator('#budgets tr[data-run-type="default"]')).toContainText('200');
  await expect(page.locator('#budgets tr[data-run-type="default"]')).toContainText('400,000');
  await expect(page.getByText('Premium requests')).toHaveCount(0);
  await expect(page.getByText('Not built yet')).toHaveCount(0);
});

test('ThemeSwitch_WhenDarkIsChosen_ShouldApplyItAndKeepItAfterAReload', async ({ page }) => {
  // REQ-020 AC9: the choice applies at once and is applied again before the first paint.
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto('/');
  const html = page.locator('html');
  const themes = page.getByRole('group', { name: 'Theme' });
  await expect(themes.getByRole('button', { name: 'System' })).toHaveAttribute('aria-pressed', 'true');
  await expect(html).not.toHaveAttribute('data-theme');

  await themes.getByRole('button', { name: 'Dark' }).click();
  await expect(html).toHaveAttribute('data-theme', 'dark');
  await expect(themes.getByRole('button', { name: 'Dark' })).toHaveAttribute('aria-pressed', 'true');

  await page.reload();
  await expect(html).toHaveAttribute('data-theme', 'dark');
  await expect(themes.getByRole('button', { name: 'Dark' })).toHaveAttribute('aria-pressed', 'true');

  await themes.getByRole('button', { name: 'System' }).click();
  await expect(html).not.toHaveAttribute('data-theme');
});
