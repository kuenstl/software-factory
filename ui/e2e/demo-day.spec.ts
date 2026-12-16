import type { Page } from '@playwright/test';
import { expect, test } from './fixtures.ts';

// A demo day through the UI, stage by stage (REQ-020 AC1, AC2; REQ-002, REQ-003, REQ-006,
// REQ-007, REQ-034): each step builds on the one before, so they run in order.
test.describe.configure({ mode: 'serial' });

let page: Page;

test.beforeAll(async ({ browser }) => {
  page = await browser.newPage();
});

test.afterAll(async () => {
  await page.close();
});

/**
 * Takes the agent's proposal from the side column and waits for its next message: Accept for the idea and
 * the why (REQ-002 AC7), Accept rules or examples for those the agent writes itself (AC23). The answer box stays empty.
 */
async function acceptProposal() {
  const messages = page.locator('#messages > li');
  const before = await messages.count();
  await expect(page.locator('#answer')).toHaveValue('');
  const accept = page.locator('#accept-proposal');
  // Accepted rules or examples get a thumbs-up instead of a turn of the developer's own (ADR-0077).
  const proposal = await accept.isVisible();
  if (proposal) {
    await accept.click();
  } else {
    await page.locator('#send-suggestion').click();
  }

  await expect(messages).toHaveCount(before + (proposal ? 1 : 2));
  if (proposal) {
    // The last examples accepted finish the chat, and the conversation folds above the draft (REQ-002 AC30).
    const fold = page.locator('#conversation:not([open]) > summary');
    if ((await fold.count()) > 0) {
      await fold.click();
    }

    await expect(messages.nth(before - 1).locator('.accepted-mark')).toBeVisible();
  }
}

test('Refinement_WhenEveryProposalIsAccepted_ShouldApproveTheSpec', async () => {
  await page.goto('/refinement/ACME-101');
  await page.getByRole('button', { name: 'Start refinement' }).click();
  await expect(page.locator('#messages > li')).toHaveCount(1);
  await expect(page.locator('#messages')).toContainText('what does this ticket change?');

  // The demo agent proposes every answer; Send accepts it, until the draft is there. Before the
  // rules it grills in a round of two questions, nothing chosen, the recommendation highlighted (REQ-002 AC16):
  // the first takes it, the second is left open and must be answered in the draft (AC20).
  const approve = page.getByRole('button', { name: 'Approve and write to Jira' });
  const send = page.getByRole('button', { name: 'Send', exact: true });
  const round = page.locator('#round');
  let grilled = false;
  for (let step = 0; step < 12 && ((await send.isVisible()) || (await round.isVisible())); step++) {
    if (await round.isVisible()) {
      await expect(page.locator('#messages > li.agent').last().locator('p')).toHaveText('Before I propose the rules, 2 questions:');
      // One tab per question, one question shown at a time, nothing chosen until the developer picks (ADR-0074, ADR-t6ss).
      const tabs = page.getByRole('tab');
      await expect(tabs).toHaveCount(2);
      await expect(tabs.first()).toHaveAttribute('aria-selected', 'true');
      await expect(page.getByRole('tabpanel')).toHaveCount(1);
      const recommended = page.getByRole('tabpanel').getByRole('radio', { name: /^Recommended / });
      await expect(recommended).not.toBeChecked();
      const sendRound = page.getByRole('button', { name: 'Send answers' });
      await expect(sendRound).toBeDisabled();
      // Picking the recommendation moves on to the next question.
      await recommended.check();
      await expect(page.getByRole('tab', { name: /Weekends/ })).toHaveAttribute('aria-selected', 'true');
      await expect(sendRound).toBeDisabled();
      const weekends = page.getByRole('tabpanel').getByRole('group', { name: /Weekends/ });
      // A real trade-off offers an alternative after the recommendation, its consequence below it (ADR-k2d5).
      const alternative = weekends.getByRole('radio', { name: /^Only on weekdays/ });
      await expect(alternative).toHaveAccessibleDescription(/Weekend nights stay at the day target/);
      await expect(weekends.locator('.option-key')).toHaveText(['1', '2', '3', '4']);
      await weekends.getByRole('radio', { name: 'Something else…' }).check();
      await expect(page.locator('.other-answer')).toBeFocused();
      await expect(sendRound).toBeDisabled();
      // The keys pick an answer as in the Copilot CLI: after the recommendation and the alternative, 4 is Leave open.
      await weekends.getByRole('radio', { name: 'Something else…' }).focus();
      await page.keyboard.press('4');
      await expect(weekends.getByRole('radio', { name: 'Leave open' })).toBeChecked();
      await expect(page.getByRole('tab', { name: /Weekends.*left open/ })).toBeVisible();
      // With every question answered, Send answers is next.
      await expect(sendRound).toBeEnabled();
      await expect(sendRound).toBeFocused();
      const before = await page.locator('#messages > li').count();
      await sendRound.click();
      await expect(page.locator('#messages > li')).toHaveCount(before + 2);
      // The sent round names each question and its pick, not "1. yes" (ADR-0077); the round turn keeps its first line.
      const sent = page.locator('#messages > li.you').last();
      await expect(sent.locator('.round-picks li')).toHaveCount(2);
      await expect(sent.locator('.round-picks li').first()).toContainText('Recommended');
      await expect(sent.locator('.round-picks li').last()).toHaveText(/Weekends\s*Left open/);
      await expect(page.locator('#messages > li.agent .proposal')).not.toContainText('Recommended:');
      grilled = true;
      continue;
    }

    await acceptProposal();
  }

  expect(grilled).toBe(true);
  // Six checks, and the check against today's code that approval needs (ADR-k99k).
  await expect(page.locator('#ready li')).toHaveCount(7);
  await expect(page.locator('#ready')).toContainText("The hidden scenarios are checked against today's code");
  // REQ-038: the rules in EARS, the examples split, the feature files highlighted.
  await expect(page.locator('#rules > ol > li')).toHaveCount(2);
  await expect(page.locator('#rule-0 .rule-head')).toContainText('EARS, state-driven');
  await expect(page.locator('#rule-0 .ears .tok-keyword')).toHaveText(['While', 'shall']);
  await expect(page.locator('#hide-0-1')).toBeChecked();
  await expect(page.locator('#hide-0-0')).not.toBeChecked();
  await page.locator('#rule-0 .feature summary').click();
  await expect(page.locator('#rule-0 .code-block .tok-keyword').first()).toHaveText('Feature');
  await expect(page.locator('#rule-0 .code-block .tok-keyword').filter({ hasText: /^(EARS|While|shall)$/ })).toHaveText(['EARS', 'While', 'shall']);
  await expect(page.locator('#impact')).toHaveCount(0);
  await expect(approve).toBeDisabled();
  await expect(page.locator('#decisions li')).toHaveCount(1);
  await expect(page.locator('#decisions')).toContainText('Yes, 06:00 is day.');
  await expect(page.locator('#open-questions li')).toHaveCount(1);
  // What still needs the developer comes first: open questions, rules, today's code, then the decisions (REQ-002 AC30).
  const order = await page.locator('#ready, #open-questions, #rules, #scenario-check, #decisions, details.scenarios, #approval-bar').evaluateAll((panels) => panels.map((p) => p.id || p.className));
  expect(order).toEqual(['ready', 'open-questions', 'rules', 'scenario-check', 'decisions', 'panel scenarios', 'approval-bar']);
  await page.locator('#open-questions').getByRole('button', { name: 'Accept recommendation' }).click();
  await expect(page.locator('#open-questions')).toHaveCount(0);
  await expect(page.locator('#decisions li')).toHaveCount(2);
  // Neither the spec nor the sub-tasks are repeated (REQ-002 AC9); sub-tasks follow with the plan (AC30, REQ-034 AC16).
  await expect(page.locator('#spec, #spec-text, #edit-spec, #subtasks')).toHaveCount(0);
  await expect(page.locator('#approval-summary')).toContainText('sub-tasks follow when the plan is approved');
  // Approval needs a check of the hidden scenarios against today's code (ADR-k99k).
  await expect(approve).toBeDisabled();
  await page.locator('#check-scenarios').click();
  await expect(page.locator('#scenario-check li')).not.toHaveCount(0, { timeout: 120_000 });
  await expect(approve).toBeEnabled();
  // While the approval writes to the tracker, the draft says how far it got (REQ-002 AC27).
  let release = () => {};
  const held = new Promise<void>((resolve) => (release = resolve));
  await page.route('**/api/refinements/*/approve', async (route) => {
    await held;
    await route.continue();
  });
  await approve.click();
  await expect(page.locator('#approve')).toHaveText('Approving…');
  await expect(page.locator('#approval-progress')).toContainText('Writing the spec as a comment on ACME-101…');
  if (process.env.SHOT) {
    await page.locator('.draft-side, #approval-progress').last().scrollIntoViewIfNeeded();
    await page.screenshot({ path: process.env.SHOT });
  }
  release();
  await expect(page.getByRole('heading', { level: 2, name: 'Approved spec' })).toBeVisible();
  await expect(page.locator('#approval-progress')).toBeHidden();
  await expect(page.getByText('Approved', { exact: true })).toBeVisible();
  // Every step is done, Approve included (REQ-002 AC31).
  await expect(page.locator('#approve-step')).toHaveClass(/filled/);
  await expect(page.locator('.steps [aria-current=step]')).toHaveCount(0);
});

test('Example_WhenItLacksGivenWhenThen_ShouldShowTheRefusalInThePage', async () => {
  await page.goto('/refinement/ACME-102');
  await page.getByRole('button', { name: 'Start refinement' }).click();
  await expect(page.locator('#messages > li')).toHaveCount(1);
  // Idea, why it matters and the rules take the proposals; the first example does not.
  for (let step = 0; step < 3; step++) {
    await acceptProposal();
  }

  await page.locator('#answer').fill('Given a target of 20 °C, it rejects 40 °C');
  await page.getByRole('button', { name: 'Send', exact: true }).click();
  // The agent explains the form in its reply; the note under the answer box does not repeat it (REQ-002 AC14).
  await expect(page.locator('#messages > li.agent').last()).toContainText('Given');
  await expect(page.getByRole('alert')).toHaveText('Not sent: see the agent’s reply above.');
  await expect(page.locator('#answer')).toHaveValue('Given a target of 20 °C, it rejects 40 °C');
});

test('PlanReview_WhenAllFiveChecksAreMet_ShouldApproveThePlan', async () => {
  await page.goto('/plan');
  await page.getByRole('row').filter({ hasText: 'ACME-101' }).getByRole('link', { name: 'Write plan' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Plan ACME-101' })).toBeVisible();
  // While the agent writes, the page shows the step and Cancel, with the keyboard on the panel (REQ-034 AC12).
  let release = () => {};
  const held = new Promise<void>((resolve) => (release = resolve));
  await page.route('**/api/plans/ACME-101/write', async (route) => {
    await held;
    await route.continue();
  });
  await page.getByRole('button', { name: 'Write plan' }).click();
  await expect(page.locator('#writing')).toBeFocused();
  await expect(page.locator('#writing [role=status]')).toHaveText('Step 1 of 2: Researching the code…');
  await expect(page.locator('#plan-state')).toHaveText('Writing plan…');
  await expect(page.getByRole('button', { name: 'Cancel' })).toBeEnabled();
  release();
  await expect(page.locator('#writing')).toHaveCount(0);

  await expect(page.locator('#checks > li')).toHaveCount(5);
  // The agent's Markdown reads as a list with code, a test check as a sentence, the risk with its reason (AC13).
  await expect(page.locator('#research li').first().locator('code').first()).toHaveText('src/Acme.Thermostat/Thermostat.cs');
  await expect(page.locator('#tasks > li').first().locator('.test-sentence')).toHaveText('Effective target when at night should be three degrees lower');
  await expect(page.locator('#tasks > li').first().locator('.test-input')).toHaveText(['23:00', '05:59']);
  await expect(page.locator('#tasks > li').first().locator('.risk-why')).toHaveText('Production code · Thermostat.cs');
  await expect(page.locator('#risk .risk-notice-head .tier')).toHaveText('Medium risk');
  await expect(page.locator('#save-state')).toHaveText('No unsaved changes');
  await expect(page.locator('#plan-state')).toHaveText('5 of 5 checks met');
  await expect(page.locator('#tasks > li')).toHaveCount(2);
  // The approval bar keeps the next step in the window; all five checks met fold to one row (REQ-034 AC15, ADR-b25v).
  await expect(page.locator('#approval-summary')).toContainText('Ready to approve: 5 of 5 checks met');
  // Approving writes one sub-task per task first (REQ-034 AC16, ADR-d6mj).
  await expect(page.locator('#approval-sub-issues')).toHaveText('Creates 2 sub-tasks in Jira, one per task');
  await expect(page.locator('#approval-summary')).toContainText('Starts implement-ticket · 2 tasks · Medium risk');
  await expect(page.locator('#approve')).toHaveClass(/primary/);
  await page.locator('#tasks').scrollIntoViewIfNeeded();
  await expect(page.locator('#approve')).toBeInViewport();
  await page.locator('#rules').scrollIntoViewIfNeeded();
  await expect(page.locator('#approve')).toBeInViewport();
  await expect(page.locator('#checks-fold')).not.toHaveAttribute('open');
  await expect(page.locator('#checks-fold summary')).toHaveText('5 of 5 checks met');
  // The run type is one line; Change opens the list (AC11).
  await expect(page.locator('#run-type-choice')).toHaveCount(0);
  await page.locator('#change-run-type').click();
  await expect(page.locator('#run-type-choice')).toBeFocused();
  await page.locator('#plan-run').getByRole('button', { name: 'Done' }).click();
  await expect(page.locator('#change-run-type')).toBeFocused();
  // A task reads as text; Edit opens it, Save draft keeps the change (REQ-034 AC5).
  await expect(page.locator('#tasks input')).toHaveCount(0);
  await page.getByRole('button', { name: 'Edit task 1' }).click();
  await expect(page.locator('#task-title-0')).toBeFocused();
  await page.locator('#task-title-0').fill('Validate the setpoint range');
  await page.getByRole('button', { name: 'Done' }).click();
  await expect(page.getByRole('button', { name: 'Edit task 1' })).toBeFocused();
  // Split shows only on a task of size L (REQ-034 AC6).
  await expect(page.getByRole('button', { name: 'Split task 1' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Edit task 1' }).click();
  await page.locator('#task-size-0').selectOption('L');
  await page.getByRole('button', { name: 'Done' }).click();
  await expect(page.getByRole('button', { name: 'Split task 1' })).toBeVisible();
  await page.getByRole('button', { name: 'Edit task 1' }).click();
  await page.locator('#task-size-0').selectOption('M');
  await page.getByRole('button', { name: 'Done' }).click();
  await expect(page.locator('#save-state')).toHaveText('Unsaved changes');
  // With unsaved changes, saving is the bar's next step (AC15).
  await expect(page.locator('#approval-summary')).toContainText('Unsaved changes: save the draft to check them');
  await expect(page.locator('#save')).toHaveClass(/primary/);
  await expect(page.locator('#approve')).not.toHaveClass(/primary/);
  await page.getByRole('button', { name: 'Save draft' }).click();
  await expect(page.locator('#tasks > li').first()).toContainText('Validate the setpoint range');
  await expect(page.locator('#plan-state')).toHaveText('5 of 5 checks met');
  // The refinement is approved, so an open question is answered on the plan and becomes a decision (REQ-034 AC7, ADR-p7zj).
  await page.locator('#edit-notes').click();
  await page.locator('#open-questions').fill('Does 06:00 still count as night?');
  await page.locator('.plan-notes').getByRole('button', { name: 'Done' }).click();
  await page.getByRole('button', { name: 'Save draft' }).click();
  await expect(page.locator('#plan-state')).toHaveText('4 of 5 checks met');
  await expect(page.locator('.plan-notes')).toContainText('answer each open question here');
  await expect(page.locator('#answer-button-0')).toBeDisabled();
  await page.getByLabel('Answer to: Does 06:00 still count as night?').fill('No, the day starts at 06:00.');
  await page.locator('#answer-button-0').click();
  await expect(page.locator('#plan-state')).toHaveText('5 of 5 checks met');
  await expect(page.locator('#decisions li')).toHaveText('Does 06:00 still count as night? Answered by demo.developer: No, the day starts at 06:00.');
  // The Jira issue type Story picks the run type (ADR-0051); approving starts the run at once.
  await expect(page.locator('#run-type')).toContainText('from Jira type Story');
  await page.getByRole('button', { name: 'Approve and start' }).click();
  await expect(page.locator('#plan-state')).toHaveText('Approved');
  await expect(page.getByText('Approved by demo.developer')).toBeVisible();
  await expect(page.locator('#run-state')).toContainText('Run 1');
  await expect(page.locator('#sub-issues li')).toHaveCount(2);
});

test('PromptLab_WhenAnotherVersionIsStarted_ShouldPairItWithTheApprovedRun', async () => {
  await page.goto('/runs');
  await expect(page.getByRole('heading', { level: 1, name: 'Prompt lab' })).toBeVisible();
  await page.getByRole('checkbox', { name: /ACME-101/ }).check();
  // Approval started v4, the default; v1 joins it as an A/B pair. In the demo, v1's pull request has findings.
  await page.getByRole('checkbox', { name: 'v4 default', exact: true }).uncheck();
  await page.getByRole('checkbox', { name: 'v1', exact: true }).check();
  await page.getByRole('button', { name: 'Start 1 run' }).click();
  await expect(page.locator('#runs tbody tr')).toHaveCount(2);
  await expect(page.locator('#runs')).toContainText('(A/B)');
  await expect(page.locator('#budget')).toContainText('2 of');
});

test('Evidence_WhenARunHasNotEnded_ShouldSayItIsWrittenWhenTheRunEnds', async () => {
  // REQ-j3p3 AC11: the v1 run just started; the scheduler starts it within 30 seconds and it runs for a while.
  const runs = (await (await page.request.get('/api/runs')).json()) as { rows: { run: { id: number } }[] };
  const newest = Math.max(...runs.rows.map((r) => r.run.id));
  await page.goto(`/implementation/${newest}`);
  await expect(page.locator('#evidence-none')).toHaveText('Written when the run ends.');
  await expect(page.locator('#evidence-download')).toHaveCount(0);
  // REQ-006 AC13: a run that has not ended can be stopped, after one question; here it is kept.
  await page.locator('#stop-run-button').click();
  await expect(page.locator('#stop-heading')).toHaveText(`Stop run ${newest}?`);
  await page.getByRole('button', { name: 'Keep it running' }).click();
  await expect(page.locator('#stop-heading')).toBeHidden();
});

test('Implementation_WhenTheRunsHaveFinished_ShouldListThemNewestFirst', async () => {
  // The scheduler starts new runs within 30 seconds.
  await expect(async () => {
    await page.goto('/implementation');
    await expect(page.locator('#summary')).toContainText('0 planned', { timeout: 1_000 });
    await expect(page.locator('#summary')).toContainText('0 running', { timeout: 1_000 });
  }).toPass({ timeout: 75_000, intervals: [2_000] });
  await expect(page.getByRole('heading', { level: 1, name: 'Implementation' })).toBeVisible();
  await expect(page.locator('#summary')).toContainText('2 succeeded');
  await expect(page.locator('#report tbody tr')).toHaveCount(2);
  await expect(page.locator('#report tbody tr').first()).toContainText('v1');
});

test('Implementation_WhenACheckFailed_ShouldShowItInTheRunsRow', async () => {
  // REQ-006 AC3, AC4: v1 fails a hidden scenario although its state is Succeeded.
  const v1 = page.locator('#report tbody tr').filter({ hasText: 'v1' });
  await expect(v1.locator('.run-problems summary .state')).toHaveText('1 hidden scenario failed');
  await v1.locator('.run-problems summary').click();
  await expect(v1.locator('.run-problems li')).toContainText('Hidden scenario:');
  await expect(v1).toContainText('Finished');
  await expect(v1).toContainText('of 400,000');
  const v4 = page.locator('#report tbody tr').filter({ hasText: 'v4' });
  await expect(v4.locator('.run-problems')).toHaveCount(0);
});

test('Implementation_WhenARunIsFollowed_ShouldOpenItsTicketAndPullRequest', async () => {
  // REQ-006 AC6.
  const row = page.locator('#report tbody tr').first();
  await expect(row.getByRole('link', { name: 'ACME-101' })).toHaveAttribute('href', '/refinement/ACME-101');
  await expect(row.getByRole('link', { name: /^Pull request #\d+$/ })).toHaveAttribute('href', /^\/review\/\d+$/);
  await expect(page.locator('#next-step')).toContainText('findings to decide on');
  await expect(page.locator('#next-step').getByRole('link', { name: 'Open the review board' })).toHaveAttribute('href', '/review');
});

test('Implementation_WhenARunIsOpened_ShouldShowWhatItDidAndWhyItStopped', async () => {
  // REQ-006 AC9: the run's own page, from its row.
  const v1 = page.locator('#report tbody tr').filter({ hasText: 'v1' });
  await v1.getByRole('link', { name: /^Run \d+$/ }).click();
  await expect(page).toHaveURL(/\/implementation\/\d+$/);
  await expect(page.getByRole('heading', { level: 1, name: /^Run \d+$/ })).toBeVisible();
  await expect(page.locator('#summary')).toContainText('ACME-101');
  await expect(page.locator('#checks')).toContainText('Hidden scenario failed:');
  await expect(page.locator('#steps li').first()).toBeVisible();
  await expect(page.locator('#test-output')).not.toBeEmpty();
  await expect(page.locator('#patch')).toContainText('diff --git');
  await expect(page.locator('#trajectory')).not.toBeEmpty();
  // REQ-006 AC12: the patch by file with highlighted hunks, the trajectory counted, raw lines one fold away.
  await expect(page.locator('#patch details.patch-file').first()).toBeVisible();
  await expect(page.locator('#patch .diff').first()).toBeVisible();
  await expect(page.locator('#trajectory-counts')).toContainText('tool call');
  await expect(page.locator('#trajectory-raw')).not.toBeVisible();
  await page.getByRole('navigation', { name: 'Breadcrumb' }).getByRole('link', { name: 'Implementation' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Implementation' })).toBeVisible();
});

test('Evidence_WhenARunHasEnded_ShouldShowItsHashCheckItAndOfferTheDownload', async () => {
  // REQ-j3p3 AC6, AC7, AC13: the v1 run's evidence bundle, at 1366 × 900 without sideways scrolling.
  await page.setViewportSize({ width: 1366, height: 900 });
  await page.goto('/implementation');
  const v1 = page.locator('#report tbody tr').filter({ hasText: 'v1' });
  await v1.getByRole('link', { name: /^Run \d+$/ }).click();
  await expect(page).toHaveURL(/\/implementation\/\d+$/);
  const id = Number(/\/implementation\/(\d+)$/.exec(page.url())![1]);
  await expect(page.getByRole('heading', { level: 2, name: 'Evidence' })).toBeVisible();
  await expect(page.locator('#evidence-sha256')).toHaveText(/^[0-9a-f]{64}$/);
  await expect(page.locator('#evidence-check')).toContainText('Intact');
  await expect(page.locator('#evidence-meta')).toContainText('KB');
  // The section follows "Checks": v1 failed a hidden scenario.
  const order = await page.locator('main section h2').allTextContents();
  expect(order.indexOf('Evidence')).toBe(order.indexOf('Checks') + 1);
  const download = page.waitForEvent('download');
  await page.locator('#evidence-download').click();
  expect((await download).suggestedFilename()).toBe(`run-${id}-evidence.zip`);
  await page.locator('#evidence-check-again').click();
  await expect(page.locator('#evidence-check')).toContainText('Intact');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
  // AC12: the review board names the run's evidence by the start of its hash and links to the section.
  const sha = (await page.locator('#evidence-sha256').textContent())!;
  await page.locator('#outcome').getByRole('link', { name: /^Pull request #\d+$/ }).click();
  await expect(page).toHaveURL(/\/review\/\d+$/);
  const link = page.locator('.evidence-link').filter({ hasText: `run ${id}` });
  await expect(link).toContainText(sha.slice(0, 12));
  await expect(link.getByRole('link', { name: `run ${id}` })).toHaveAttribute('href', `/implementation/${id}#evidence`);
  await page.setViewportSize({ width: 1280, height: 720 });
});

test('Metrics_WhenTheRunsHaveFinished_ShouldRateThemAndCompareTheAbPair', async () => {
  // REQ-035: the A/B pair of the demo day, both versions succeeded and opened a pull request.
  await page.goto('/metrics');
  await expect(page.locator('#ended')).toHaveText('2 ended runs');
  await expect(page.locator('#autonomy')).toContainText('2 of 2 ended runs succeeded on their own');
  await expect(page.locator('#gates [data-gate="Hidden scenarios"]')).toContainText('1 of 2 passed');
  await expect(page.getByRole('heading', { level: 3, name: 'A/B comparisons' })).toBeVisible();
  await expect(page.locator('.ab .winner')).toContainText('v4');
  await expect(page.locator('.ab')).toContainText('Better: v4');
});

test('ReviewBoard_WhenAFindingIsAccepted_ShouldPostItToThePullRequest', async () => {
  // REQ-026 AC14: the A/B pair is listed together; each pull request opens on its own page.
  await page.goto('/review');
  const rows = page.locator('.review-list .pr-row');
  await expect(rows).toHaveCount(2);
  await expect(page.locator('section.review')).toHaveCount(0);
  await rows.filter({ hasText: /[1-9]\d* open findings?/ }).click();
  await expect(page).toHaveURL(/\/review\/\d+$/);
  const review = page.locator('section.review');
  await expect(review.locator('.finding-row').first()).toBeVisible();
  await expect(review.getByRole('button', { name: 'Run AI review again' })).toBeVisible();
  // ADR-pr4m: diff lines carry no line numbers and never take another page's rules (a sticky `.context` drew them over each other).
  await expect(review.locator('.diff .ln')).toHaveCount(0);
  await expect(review.locator('.diff-line.line-context').first()).toHaveCSS('position', 'static');

  const [first, second] = [review.locator('.finding-row').nth(0), review.locator('.finding-row').nth(1)];
  // REQ-026 AC3: a finding names its state as a dot and a word.
  await expect(first.locator('.decision .state')).toHaveText('Open');
  await first.getByRole('button', { name: 'Accept' }).click();
  await expect(first.locator('.decision .state')).toHaveText('Will be posted');
  await expect(first.getByRole('button', { name: 'Accept' })).toHaveAttribute('aria-pressed', 'true');
  await second.getByRole('button', { name: 'Dismiss' }).click();
  await expect(second.getByRole('button', { name: 'Dismiss' })).toHaveAttribute('aria-pressed', 'true');

  await review.getByRole('button', { name: 'Post 1 accepted finding to the pull request' }).click();
  await expect(first.getByText('Posted')).toBeVisible();
  await expect(second.getByRole('button', { name: 'Dismiss' })).toHaveAttribute('aria-pressed', 'true');
});

test('ReviewBoard_WhenAFileIsMarkedViewed_ShouldFoldItAndCountIt', async () => {
  // REQ-026 AC6: progress is counted in files, and a viewed file folds to its head.
  const review = page.locator('section.review');
  const file = review.locator('.review-file').first();
  await expect(review.locator('.tally')).toHaveText(/^0 of \d+ files? viewed$/);
  await expect(file.locator('.hunk').first()).toBeVisible();

  await file.getByRole('checkbox', { name: 'Viewed' }).check();

  await expect(file.getByRole('checkbox', { name: 'Viewed' })).toBeChecked();
  await expect(file.locator('.hunk')).toHaveCount(0);
  await expect(review.locator('.tally')).toHaveText(/^1 of \d+ files? viewed$/);

  // REQ-026 AC4: the file tree on the left marks the file viewed with a filled dot.
  await expect(page.locator('.files .file-row.viewed .file-dot.filled')).toHaveCount(1);
});

test('ReviewBoard_WhenTheLayoutToggleIsPressed_ShouldShowTheDiffSideBySide', async () => {
  // REQ-026 AC2: one toggle button switches between unified and side by side.
  const toggle = page.getByRole('button', { name: 'Side by side' });
  await expect(toggle).toHaveCount(1);
  await expect(toggle).toHaveAttribute('aria-pressed', 'false');
  await expect(page.locator('.diff.unified').first()).toBeVisible();

  await toggle.click();

  await expect(toggle).toHaveAttribute('aria-pressed', 'true');
  await expect(page.locator('.diff.split').first()).toBeVisible();
  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-pressed', 'false');
});

test('ReviewBoard_WhenAcceptedFindingsAreFixed_ShouldAddACommitAndShowTheAgentsNotes', async () => {
  // REQ-4gb8 AC3: each file head names why the agent changed the file, as the agent's own account.
  const review = page.locator('section.review');
  await expect(review.locator('.agent-note-label').first()).toHaveText(/^Agent's note, run \d+$/);

  // REQ-nj7d AC2, AC7: the posted finding is still left to fix; one run adds a commit and the board re-reviews.
  await review.getByRole('button', { name: 'Fix 1 accepted finding' }).click();
  await expect(review.locator('.fix-run')).toContainText(/: (planned|running|pushed)\.$/);
  const address = page.url();
  await expect(async () => {
    await page.goto(address);
    await expect(page.locator('section.review .fix-run')).toContainText(': pushed.', { timeout: 1_000 });
  }).toPass({ timeout: 75_000, intervals: [2_000] });
  await expect(page.locator('section.review .agent-note-label').filter({ hasText: /^Agent's note, fix run \d+$/ }).first()).toBeVisible();
  await expect(page.locator('section.review').getByRole('button', { name: /^Fix \d+ accepted findings?$/ })).toHaveCount(0);
  await expect(page.locator('section.review .decision .state').filter({ hasText: /^Posted, fix run \d+$/ })).toHaveCount(1);
});

test('AuditLog_AfterTheDemoDay_ShouldListTheWritesOfTheDemoUser', async () => {
  await page.goto('/audit');
  await expect(page.locator('main')).toContainText('demo.developer');
});
