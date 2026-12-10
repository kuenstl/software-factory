import { expect, test } from './fixtures.ts';

// The getting-started page after the setup (REQ-036), against the demo backend.

test('GettingStarted_WhenTheSetupWorks_ShouldFoldTheChecksIntoOneLine', async ({ page }) => {
  await page.goto('/start');
  await expect(page.getByRole('heading', { level: 1, name: 'Getting started' })).toBeVisible();
  await expect(page.locator('#setup-mode')).toContainText('Demo mode:');
  await expect(page.locator('#setup-tally')).toHaveText('4 of 4 done');
  await expect(page.getByText('The setup works: all 4 checks pass.')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Open health & settings' })).toHaveCount(0);

  const checks = page.locator('#setup-checks > li');
  await expect(checks.first()).toBeHidden();
  await page.getByText('Show checks').click();
  await expect(checks).toHaveCount(4);
  await expect(checks.filter({ hasText: 'Done' })).toHaveCount(4);
  await expect(checks.filter({ hasText: 'Tickets from Jira' }).locator('code')).toHaveText(/UTC$/);
});

test('GettingStarted_WhenATicketWaits_ShouldMakeItsRefinementThePrimaryAction', async ({ page }) => {
  await page.goto('/start');
  const steps = page.locator('#first-ticket > li');
  await expect(steps).toHaveCount(4);
  await expect(steps.locator('.stage')).toHaveText(['I', 'II', 'III', 'IV']);
  await expect(steps.first()).toHaveAttribute('aria-current', 'step');

  const primary = page.locator('#first-ticket a.button.primary');
  await expect(primary).toHaveCount(1);
  await expect(primary).toHaveText(/^Refine ACME-\d+$/);
  await primary.click();
  await expect(page).toHaveURL(/\/refinement\/ACME-\d+$/);
  await expect(page.getByRole('heading', { level: 1, name: /^Refine ACME-\d+$/ })).toBeVisible();
});

test('StartNotice_WhenHidden_ShouldStayHiddenOnTheOverview', async ({ page }) => {
  await page.goto('/');
  const notice = page.locator('#start-notice');
  await expect(notice).toBeVisible();
  await notice.getByRole('link', { name: 'Getting started' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Getting started' })).toBeVisible();

  await page.getByRole('button', { name: 'Go to Needs you' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Needs you' })).toBeVisible();
  await expect(notice).toHaveCount(0);
  await page.reload();
  await expect(page.getByRole('heading', { level: 1, name: 'Needs you' })).toBeVisible();
  await expect(notice).toHaveCount(0);
});

test('StartNotice_WhenHideIsPressed_ShouldGoAway', async ({ page }) => {
  await page.goto('/');
  await page.locator('#start-notice').getByRole('button', { name: 'Hide' }).click();
  await expect(page.locator('#start-notice')).toHaveCount(0);
});
