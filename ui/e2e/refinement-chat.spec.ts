import type { Route } from '@playwright/test';
import { expect, test } from './fixtures.ts';

// The refinement chat as a conversation (REQ-002 AC13-AC15).
// ACME-107: a ticket the other specs leave alone. The tests run in order, on one refinement.
test.describe.configure({ mode: 'serial' });

const messages = '#messages > li';

test('RefinementChat_WhenEnterIsPressed_ShouldSendTheAnswer', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.getByRole('button', { name: 'Start refinement' }).click();
  await expect(page.locator(messages)).toHaveCount(1);
  await expect(page.getByRole('log', { name: 'Conversation' })).toContainText('what does this ticket change?');
  await expect(page.locator('#suggested')).toBeVisible();

  await page.locator('#answer').press('Enter');
  await expect(page.locator(messages)).toHaveCount(3);
  await expect(page.locator(`${messages}.you`)).toHaveCount(1);
});

test('RefinementChat_WhenShiftEnterIsPressed_ShouldStartANewLine', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  const answer = page.locator('#answer');
  await answer.fill('first line');
  await expect(page.locator('#suggested')).toHaveCount(0);
  await answer.press('Shift+Enter');
  await answer.pressSequentially('second line');
  await expect(answer).toHaveValue('first line\nsecond line');
  await expect(page.locator(messages)).toHaveCount(3);
});

test('RefinementChat_WhenTheAnswerIsEmpty_ShouldNotOfferSend', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.locator('#answer').fill('   ');
  await expect(page.getByRole('button', { name: 'Send' })).toBeDisabled();
  await page.locator('#answer').fill('Developers see a number, not NaN, on the first day.');
  await expect(page.getByRole('button', { name: 'Send' })).toBeEnabled();
});

test('RefinementChat_WhileTheReplyIsPending_ShouldShowTheAnswerAndThatTheAgentThinks', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  let release!: () => void;
  const held = new Promise<void>((resolve) => (release = resolve));
  await page.route('**/api/refinements/*/reply', async (route: Route) => {
    await held;
    await route.continue();
  });

  await page.locator('#answer').fill('Developers see a number, not NaN, on the first day.');
  await page.locator('#answer').press('Enter');
  await expect(page.locator('#pending')).toContainText('Developers see a number, not NaN, on the first day.');
  await expect(page.locator('#pending')).toContainText('Thinking');
  release();
  await expect(page.locator(messages)).toHaveCount(5);
  await expect(page.locator('#pending')).toHaveCount(0);
  // The newest turn and the answer box are in view.
  await expect(page.locator(messages).last()).toBeInViewport();
  await expect(page.locator('#answer')).toBeInViewport();
});

test('RefinementChat_WhenTheConversationIsLongerThanTheWindow_ShouldKeepTheHeadAndTheAnswerBoxInView', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 480 });
  await page.goto('/refinement/ACME-107');
  await expect(page.locator(messages)).toHaveCount(5);
  // The conversation scrolls on its own; the window does not.
  const column = page.locator('.main');
  await expect.poll(() => column.evaluate((e) => e.scrollHeight > e.clientHeight)).toBe(true);
  await column.evaluate((e) => (e.scrollTop = 0));
  await expect(page.locator(messages).first()).toBeInViewport();
  await expect(page.locator('#answer')).toBeInViewport();
  await column.evaluate((e) => (e.scrollTop = e.scrollHeight));
  await expect(page.locator(messages).last()).toBeInViewport();
  await expect(page.getByRole('heading', { level: 1 })).toBeInViewport();
  await expect(page.getByRole('list', { name: 'Steps' })).toBeInViewport();
  await expect(page.locator('#answer')).toBeInViewport();
  expect(await page.evaluate(() => document.scrollingElement!.scrollHeight - window.innerHeight)).toBe(0);
});

test('StartOver_WhenCancelled_ShouldKeepTheConversation', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.getByRole('button', { name: 'Start over' }).click();
  const dialog = page.getByRole('dialog', { name: 'Start over?' });
  await expect(dialog).toBeVisible();
  await dialog.getByRole('button', { name: 'Keep the conversation' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.locator(messages)).toHaveCount(5);
});

test('StartOver_WhenConfirmed_ShouldBeginAgain', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.getByRole('button', { name: 'Start over' }).click();
  await page.getByRole('dialog', { name: 'Start over?' }).getByRole('button', { name: 'Start over' }).click();
  await expect(page.locator(messages)).toHaveCount(1);
});

test('RefinementChat_WhenTheConversationIsShort_ShouldShowTheAnswerBoxAtTheBottomOfTheWindow', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await expect(page.locator(messages)).toHaveCount(1);
  const composer = await page.locator('.composer').boundingBox();
  const height = page.viewportSize()!.height;
  expect(Math.round(composer!.y + composer!.height)).toBe(height);
});

// REQ-038: a rule that is not EARS is refused; the draft highlights the rules and lets the developer hide examples.
test('Rules_WhenARuleIsNotEars_ShouldBeRefusedWithTheForm', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  for (let step = 0; step < 2; step++) {
    await page.locator('#answer').press('Enter');
    await expect(page.locator(messages)).toHaveCount(3 + 2 * step);
  }

  await page.locator('#answer').fill('Empty history shows zero');
  await page.locator('#answer').press('Enter');
  await expect(page.locator(`${messages}.agent`).last()).toContainText('is not an EARS rule yet');
  const hint = page.locator(`${messages}.agent`).last();
  await expect(hint.locator('.tok-keyword').filter({ hasText: /^While$/ }).first()).toBeVisible();
  await expect(hint.locator('.tok-keyword').filter({ hasText: /^shall$/ }).first()).toBeVisible();
});

test('Draft_WhenAnExampleIsHidden_ShouldMoveItToTheHiddenFeatureFile', async ({ page }) => {
  // After a reload the answer box holds the agent's proposal again; accept each until the draft is there.
  await page.goto('/refinement/ACME-107');
  while ((await page.locator('#draft-heading').count()) === 0) {
    const reply = page.waitForResponse('**/api/refinements/*/reply');
    await page.locator('#answer').press('Enter');
    await reply;
    await expect(page.locator('#pending')).toHaveCount(0);
  }

  await expect(page.locator(`${messages}.you`).last().locator('.tok-keyword').first()).toHaveText('Given');
  await expect(page.locator('#hide-0-1')).toBeChecked();
  await expect(page.locator('details.scenarios summary')).toContainText('Hidden scenarios (1)');
  await page.locator('#hide-0-1').uncheck();
  await expect(page.locator('details.scenarios summary')).toContainText('Hidden scenarios (0)');
  await expect(page.locator('#rule-0 .example-state').nth(1)).toHaveText('Visible');
});
