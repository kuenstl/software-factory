import { expect, test } from './fixtures.ts';

// Context for the refinement chat and new features (REQ-037). ACME-108 is a ticket the other specs
// leave alone; the new feature is the last thing the run creates (this file runs last).
test.describe.configure({ mode: 'serial' });

const contextItems = '#context > li';

test('RefinementContext_WhenAJiraIssueAndAFileAreAdded_ShouldListThemAndAskAgain', async ({ page }) => {
  await page.goto('/refinement/ACME-108');
  await page.getByRole('button', { name: 'Start refinement' }).click();
  await expect(page.getByRole('log', { name: 'Conversation' })).toContainText('what does this ticket change?');

  await page.getByLabel('Add a Jira or GitHub issue').fill('ACME-103');
  await page.getByRole('button', { name: 'Add issue' }).click();
  await expect(page.locator(contextItems)).toHaveCount(1);
  await expect(page.locator(contextItems).first()).toContainText('Warn when the battery is low');
  await expect(page.getByRole('log', { name: 'Conversation' })).toContainText('I added Jira ACME-103 to the context.');
  await expect(page.getByLabel('Add a Jira or GitHub issue')).toHaveValue('');

  await page.locator('#context-file').setInputFiles({ name: 'notes.md', mimeType: 'text/markdown', buffer: Buffer.from('# Retro\nKeep it short.') });
  await expect(page.locator(contextItems)).toHaveCount(2);
  await expect(page.locator(contextItems).nth(1)).toContainText('notes.md');
});

test('RefinementContext_WhenRefusedOrRemoved_ShouldSayWhyAndDropTheItem', async ({ page }) => {
  await page.goto('/refinement/ACME-108');
  await page.getByLabel('Add a Jira or GitHub issue').fill('ACME-999');
  await page.getByRole('button', { name: 'Add issue' }).click();
  await expect(page.getByRole('alert')).toContainText('ACME-999 does not exist in Jira.');

  await page.locator('#context-file').setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: Buffer.from([0x89, 0x50, 0x00, 0x00]) });
  await expect(page.getByRole('alert')).toContainText('not a text file');

  await page.getByRole('button', { name: 'Remove File notes.md' }).click();
  await expect(page.locator(contextItems)).toHaveCount(1);
});

test('NewFeature_WhenRefinedAndApproved_ShouldBeCreatedInJira', async ({ page }) => {
  await page.goto('/refinement');
  await page.getByRole('link', { name: 'New feature' }).click();
  await page.getByLabel('Summary').fill('Frost protection');
  await page.getByLabel('What you have in mind (optional)').fill('Keep pipes from freezing while the residents are away.');
  await page.getByRole('button', { name: 'Start refinement' }).click();

  await expect(page).toHaveURL(/\/refinement\/new\/\d+$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('New feature');
  await expect(page.locator('#answer')).toHaveValue('Keep pipes from freezing while the residents are away.');

  // Five steps for one rule: idea, why, rules, examples, plan.
  for (let turn = 0; turn < 5; turn++) {
    await expect(page.getByRole('button', { name: 'Send' })).toBeEnabled();
    await page.locator('#answer').press('Enter');
    await expect(page.locator('#pending')).toHaveCount(0);
  }

  await expect(page.locator('#ready .state.bad')).toHaveCount(0);
  await page.getByRole('button', { name: 'Approve and create in Jira' }).click();
  await expect(page.locator('.notice')).toContainText('Written to Jira: the new issue ACME-');

  await page.goto('/refinement');
  await expect(page.locator('#new-features')).toHaveCount(0);
  await expect(page.locator('#refinements')).toContainText('Frost protection');
});
