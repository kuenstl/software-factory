import type { APIResponse, Page, Route } from '@playwright/test';
import { expect, test } from './fixtures.ts';

// The refinement chat as a conversation (REQ-002 AC13-AC15).
// ACME-107: a ticket the other specs leave alone. The tests run in order, on one refinement.
test.describe.configure({ mode: 'serial' });

const messages = '#messages > li';

/** The refinement view as JSON, which the tests below change on its way to the page. */
type RefinementViewJson = any;

const write = { 'X-Factory-Request': '1' };

/** Brings ACME-107 to a draft through the API, so a test drives only the draft in the page. */
async function draftThroughTheApi(page: Page) {
  let refinement = await (await page.request.post('/api/refinements/ACME-107/start', { headers: write })).json();
  const fallback: Record<string, string> = {
    Why: 'Residents see how long they heated, so that they can save energy.',
    Examples: 'Given a week without heating, when the statistics open, then they show 0 h'
  };
  for (let step = 0; step < 20 && refinement.step !== 'Done'; step++) {
    const path = refinement.round.length > 0 ? 'move-on' : 'reply';
    const answer = refinement.suggestion || fallback[refinement.step] || 'The statistics show the heating hours per week.';
    const response = await page.request.post(`/api/refinements/${refinement.id}/${path}`, { headers: write, data: { answer } });
    expect(response.ok()).toBe(true);
    refinement = (await response.json()).refinement;
  }

  expect(refinement.step).toBe('Done');
}

test('RefinementChat_WhenEnterIsPressed_ShouldSendTheAnswer', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.getByRole('button', { name: 'Start refinement' }).click();
  await expect(page.locator(messages)).toHaveCount(1);
  await expect(page.getByRole('log', { name: 'Conversation' })).toContainText('what does this ticket change?');
  // The agent never fills the answer box; its proposal stands in the side column (REQ-002 AC7).
  await expect(page.locator('#answer')).toHaveValue('');
  await expect(page.locator('#suggestion')).toBeVisible();
  // The agent read the code before its first question (REQ-002 AC25, ADR-0073).
  const research = page.getByRole('region', { name: 'In the code today' });
  // To change is open, Already there folded with its count (ADR-0077).
  await expect(research.locator('#research-changes')).toHaveAttribute('open', '');
  await expect(research.locator('#research-existing')).not.toHaveAttribute('open');
  await expect(research.locator('#research-existing summary')).toHaveText(/Already there\s*\d+/);
  await research.locator('#research-existing summary').click();
  await expect(research).toContainText('NaN');

  await page.locator('#answer').fill('Residents see the heating hours per week.');
  await page.locator('#answer').press('Enter');
  await expect(page.locator(messages)).toHaveCount(3);
  await expect(page.locator(`${messages}.you`)).toHaveCount(1);
  await expect(page.locator('#answer')).toHaveValue('');
});

test('Suggestion_WhenTakenIntoTheAnswerBox_ShouldFillTheEmptyBoxOnly', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  const suggestion = (await page.locator('#suggestion .proposal').innerText()).trim();
  const use = page.locator('#use-suggestion');
  await page.locator('#answer').fill('my own words');
  await expect(use).toBeDisabled();
  await page.locator('#answer').fill('');
  await use.click();
  await expect(page.locator('#answer')).toHaveValue(suggestion);
  await expect(page.locator('#answer')).toBeFocused();
  await page.locator('#answer').fill('');
  await expect(page.locator(messages)).toHaveCount(3);
});

test('RefinementChat_WhenShiftEnterIsPressed_ShouldStartANewLine', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  const answer = page.locator('#answer');
  await answer.fill('first line');
  await answer.press('Shift+Enter');
  await answer.pressSequentially('second line');
  await expect(answer).toHaveValue('first line\nsecond line');
  await expect(page.locator(messages)).toHaveCount(3);
});

test('RefinementChat_WhenTheAnswerIsEmpty_ShouldNotOfferSend', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.locator('#answer').fill('   ');
  await expect(page.getByRole('button', { name: 'Send', exact: true })).toBeDisabled();
  await page.locator('#answer').fill('Developers see a number, not NaN, on the first day.');
  await expect(page.getByRole('button', { name: 'Send', exact: true })).toBeEnabled();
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

test('RefinementChat_WhenTheAgentReplies_ShouldScrollToTheBottom', async ({ page }) => {
  // ACME-102 from the start, as the Start over tests leave it; ACME-107 stays as the other tests need it.
  const started = await (await page.request.post('/api/refinements/ACME-102/start', { headers: write })).json();
  expect((await page.request.post(`/api/refinements/${started.id}/restart`, { headers: write })).ok()).toBe(true);
  await page.setViewportSize({ width: 1280, height: 480 });
  await page.goto('/refinement/ACME-102');
  const column = page.locator('.main');
  const atBottom = () => column.evaluate((e) => Math.abs(e.scrollHeight - e.clientHeight - e.scrollTop) <= 2);
  // Opening the page shows the bottom: the newest turn, its buttons and the answer box (REQ-002 AC13).
  await expect.poll(atBottom).toBe(true);
  for (let turn = 0; turn < 3; turn++) {
    await column.evaluate((e) => (e.scrollTop = 0));
    await page.locator('#send-suggestion, #accept-proposal').first().click();
    await expect(page.locator('#pending')).toHaveCount(0);
    await expect.poll(atBottom).toBe(true);
    await expect(page.locator('#to-end')).toHaveCount(0);
  }

  // Scrolled up, a small button goes back to the end (ADR-0077).
  await column.evaluate((e) => (e.scrollTop = 0));
  await page.locator('#to-end').click();
  await expect.poll(atBottom).toBe(true);
  await expect(page.locator('#to-end')).toHaveCount(0);

  await expect(page.locator('#answer')).toBeInViewport();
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

// REQ-002 AC32 (ADR-gzq6): once confirmed, the old turns leave at once and the agent's work shows until its first question.
test('StartOver_WhileTheAgentStartsOver_ShouldShowItsActivityInsteadOfTheOldConversation', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.locator('#send-suggestion').click();
  await expect(page.locator(messages)).toHaveCount(3);
  let release!: () => void;
  const held = new Promise<void>((resolve) => (release = resolve));
  await page.route('**/api/refinements/*/restart', async (route: Route) => {
    await held;
    await route.continue();
  });

  await page.locator('#start-over').click();
  await page.getByRole('dialog', { name: 'Start over?' }).getByRole('button', { name: 'Start over' }).click();

  await expect(page.locator('#restarting')).toBeVisible();
  await expect(page.locator('#restarting')).toBeFocused();
  await expect(page.locator('#restarting #agent-activity [role="status"]')).toBeVisible();
  await expect(page.locator(messages)).toHaveCount(0);
  await expect(page.locator('#start-over')).toHaveText('Starting over…');
  await expect(page.locator('#start-over')).toBeDisabled();
  await expect(page.locator('#discard')).toBeDisabled();
  release();
  await expect(page.locator('#restarting')).toHaveCount(0);
  await expect(page.locator(messages)).toHaveCount(1);
  await expect(page.locator('#start-over')).toHaveText('Start over');
});

// REQ-002 AC32: a refused restart brings the conversation back and says why.
test('StartOver_WhenRefused_ShouldBringTheConversationBackWithTheReason', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.route('**/api/refinements/*/restart', (route: Route) =>
    route.fulfill({ status: 409, json: { title: 'Refused', detail: 'An approved refinement is read-only' } })
  );

  await page.locator('#start-over').click();
  await page.getByRole('dialog', { name: 'Start over?' }).getByRole('button', { name: 'Start over' }).click();

  await expect(page.locator('#restart-problem')).toContainText('An approved refinement is read-only');
  await expect(page.locator(messages)).toHaveCount(1);
});

// REQ-002 AC34 (ADR-gzq6): Discard asks first; cancelling keeps everything.
test('Discard_WhenCancelled_ShouldKeepTheRefinement', async ({ page }) => {
  await page.goto('/refinement/ACME-107');
  await page.locator('#discard').click();
  const dialog = page.getByRole('dialog', { name: 'Discard this refinement?' });
  await expect(dialog).toContainText('Nothing is written to Jira');
  await dialog.getByRole('button', { name: 'Keep it' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.locator(messages)).toHaveCount(1);
});

// REQ-002 AC34: a new feature given up leaves the Refine page.
test('Discard_WhenANewFeatureIsDiscarded_ShouldGoToTheRefineListWithoutIt', async ({ page }) => {
  const started = await (await page.request.post('/api/refinements/new', { headers: write, data: { idea: 'Show the outside temperature.' } })).json();
  await page.goto(`/refinement/new/${started.id}`);

  await page.locator('#discard').click();
  const dialog = page.getByRole('dialog', { name: 'Discard this refinement?' });
  await expect(dialog).toContainText('The new feature, its conversation, its draft and its context are deleted.');
  await dialog.locator('#confirm-discard').click();

  await expect(page).toHaveURL(/\/refinement$/);
  await expect(page.locator('#new-features')).toHaveCount(0);
  expect((await page.request.get(`/api/refinements/new/${started.id}`)).status()).toBe(404);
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
    await page.locator('#send-suggestion').click();
    await expect(page.locator(messages)).toHaveCount(3 + 2 * step);
  }

  // Rules written out without a name are refused with the form (REQ-002 AC8).
  await page.locator('#answer').fill('the energy screen shall show zero');
  await page.locator('#answer').press('Enter');
  await expect(page.locator(`${messages}.agent`).last()).toContainText('is not an EARS rule yet');
  const hint = page.locator(`${messages}.agent`).last();
  await expect(hint.locator('.tok-keyword').filter({ hasText: /^While$/ }).first()).toBeVisible();
  await expect(hint.locator('.tok-keyword').filter({ hasText: /^shall$/ }).first()).toBeVisible();
});

test('Draft_WhenAnExampleIsHidden_ShouldMoveItToTheHiddenFeatureFile', async ({ page }) => {
  // After a reload the page offers the agent's proposal again; take each until the draft is there.
  await page.goto('/refinement/ACME-107');
  while ((await page.locator('#draft-heading').count()) === 0) {
    await expect(page.locator('#answer')).toBeVisible();
    const reply = page.waitForResponse('**/api/refinements/*/reply');
    const accept = page.locator('#accept-proposal');
    if ((await accept.count()) > 0) {
      await accept.click();
    } else {
      await page.locator('#send-suggestion').click();
    }

    await reply;
    await expect(page.locator('#pending')).toHaveCount(0);
  }

  // The agent wrote the examples; its turn shows them with the clause words marked (REQ-002 AC23).
  // The finished conversation is folded above the draft (AC30): open it to read the turn.
  await page.locator('#conversation > summary').click();
  await expect(page.locator(`${messages}.agent .proposal`).last().locator('.tok-keyword').first()).toHaveText('Given');
  await expect(page.locator('#hide-0-1')).toBeChecked();
  await expect(page.locator('details.scenarios summary')).toContainText('Hidden scenarios (2)');
  await page.locator('#hide-0-1').uncheck();
  await expect(page.locator('details.scenarios summary')).toContainText('Hidden scenarios (1)');
  await expect(page.locator('#rule-0 .example-state').nth(1)).toHaveText('Visible');
});

test('Draft_WhenTheAgentStopsAsking_ShouldFoldTheConversationAndKeepApproveInView', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.goto('/refinement/ACME-107');
  // The conversation is one folded row with its number of turns; the draft comes first (REQ-002 AC30, ADR-0083).
  const fold = page.locator('#conversation');
  await expect(fold).not.toHaveAttribute('open');
  await expect(fold.locator('summary')).toContainText(/Conversation\s*\d+ turns/);
  await expect(page.locator(messages).first()).toBeHidden();
  await expect(page.locator('#draft-heading')).toBeInViewport();
  // The approval bar says whether the draft is ready and what approval writes, and stays in the window.
  await expect(page.locator('#approval-summary')).toContainText(/\d+ of \d+ checks met/);
  await expect(page.locator('#approval-summary')).toContainText('sub-tasks follow when the plan is approved');
  await expect(page.locator('#approve')).toBeInViewport();
  await page.locator('#decisions, details.scenarios').last().scrollIntoViewIfNeeded();
  await expect(page.locator('#approve')).toBeInViewport();
  await page.locator('#ready').scrollIntoViewIfNeeded();
  await expect(page.locator('#approve')).toBeInViewport();
  // Opening the fold shows every turn.
  await fold.locator('summary').click();
  await expect(page.locator(messages).first()).toBeVisible();
  // The step row ends with Approve, current while the draft waits; the agent's last turn links to the draft (REQ-002 AC31).
  await expect(page.locator('#approve-step')).toHaveAttribute('aria-current', 'step');
  await expect(page.locator('.steps [aria-current=step]')).toHaveCount(1);
  await expect(page.locator(`${messages}.agent`).last().locator('#go-to-draft')).toHaveText('Go to draft');
  await expect(page.locator('#go-to-draft')).toHaveCount(1);
  await page.locator('#go-to-draft').click();
  await expect(page.locator('#draft-heading')).toBeInViewport();
});

test('SendBack_WhenTheDraftGoesBackWithAReason_ShouldAskForTheRulesAgainAndNameTheReason', async ({ page }) => {
  // REQ-002 AC21: the draft is reached through the API; only sending it back is done in the page.
  await draftThroughTheApi(page);
  await page.goto('/refinement/ACME-107');
  const sendBack = page.locator('#send-back');
  await sendBack.click();
  const dialog = page.getByRole('dialog', { name: 'Send the draft back?' });
  await expect(dialog.getByRole('button', { name: 'Send back' })).toBeDisabled();
  await dialog.getByLabel('Why does the draft go back?').fill('A rule for an empty week is missing.');
  await dialog.getByRole('button', { name: 'Send back' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.locator(`${messages}.you`).last()).toContainText('Sent the draft back: A rule for an empty week is missing.');
  await expect(page.locator(`${messages}.agent`).last()).toContainText('A rule for an empty week is missing.');
  await expect(sendBack).toBeHidden();
});

test('ScenarioCheck_WhenTheDraftIsCheckedAgainstTodaysCode_ShouldListEachScenarioWithTheCommit', async ({ page }) => {
  // REQ-002 AC22, ADR-0050: ACME-107's empty-week rule fails today, the averaging rule already holds.
  await draftThroughTheApi(page);
  await page.goto('/refinement/ACME-107');
  await page.locator('#check-scenarios').click();
  const check = page.locator('#scenario-check');
  await expect(check.locator('li')).not.toHaveCount(0, { timeout: 120_000 });
  await expect(check).toContainText('Checked on');
  await expect(check).toContainText('fails today');
  await expect(check).toContainText('already passes today: guards existing behaviour');
  await expect(page.locator('#ready')).toContainText("A hidden scenario fails on today's code");
});

test('ApprovalBar_WhenTheCheckAgainstTodaysCodeIsDue_ShouldOfferItBesideApprove', async ({ page }) => {
  // REQ-002 AC30, ADR-k99k: the check approval needs is where the eye already is, not only far up in the draft.
  // Started over, so no check of an earlier test counts.
  const started = await (await page.request.post('/api/refinements/ACME-107/start', { headers: write })).json();
  expect((await page.request.post(`/api/refinements/${started.id}/restart`, { headers: write })).ok()).toBe(true);
  await draftThroughTheApi(page);
  await page.goto('/refinement/ACME-107');
  const bar = page.locator('#approval-bar');
  await expect(bar.locator('#check-scenarios-bar')).toHaveText("Check against today's code");
  await expect(bar.locator('#approve')).toBeDisabled();
  await bar.locator('#check-scenarios-bar').click();
  await expect(page.locator('#scenario-check li')).not.toHaveCount(0, { timeout: 120_000 });
  await expect(bar.locator('#check-scenarios-bar')).toHaveCount(0);
  await expect(page.locator('#ready')).not.toContainText("The hidden scenarios are checked against today's code");
});

test('ApprovalBar_WhenACheckRuns_ShouldShowItsStepElapsedTimeAndCancel', async ({ page }) => {
  // REQ-002 AC35, ADR-mj3n: a check the factory started on its own, as the page reads it while it runs.
  await draftThroughTheApi(page);
  await changeTheView(page, (view) => {
    view.refinement.checking = { step: 'Scenarios', startedAt: new Date(Date.now() - 65_000).toISOString(), startedBy: 'factory', automatic: true, commit: '0123456789abcdef' };
    withoutACheck(view);
  });
  await page.goto('/refinement/ACME-107');
  const bar = page.locator('#approval-bar');
  await expect(bar.locator('#check-step')).toHaveText('Step 2 of 2: Running the hidden scenarios on 0123456789… · started by the factory');
  await expect(bar.locator('#check-elapsed')).toContainText('1 min');
  await expect(bar.locator('#cancel-check')).toBeVisible();
  await expect(bar.locator('#check-scenarios-bar')).toHaveCount(0);
  await expect(page.locator('#approval-summary')).toContainText("Checking against today's code…");
  await expect(bar.locator('#approve')).toBeDisabled();
  await expect(bar.locator('#save')).toBeEnabled();
  await expect(page.locator('#check-scenarios')).toBeDisabled();
});

test('ScenarioCheck_WhenTheLastCheckFailed_ShouldSayWhyAndOfferCheckAgain', async ({ page }) => {
  // REQ-002 AC35: an automatic check nobody pressed for still says why it stopped.
  await draftThroughTheApi(page);
  await changeTheView(page, (view) => {
    view.refinement.checkFailure = 'The check stopped with an error; the backend log has the details. Check again to retry.';
    withoutACheck(view);
  });
  await page.goto('/refinement/ACME-107');
  await expect(page.locator('#check-failure')).toContainText('The last check stopped: The check stopped with an error');
  await expect(page.locator('#check-scenarios-bar')).toHaveText('Check again');
});

test('ScenarioCheck_WhenAStepHasNoBinding_ShouldNameTheStepAndSayWhatToDo', async ({ page }) => {
  // REQ-002 AC22, ADR-0081: the demo's bindings know every step, so the stored check is changed on its way to the page.
  await draftThroughTheApi(page);
  await page.goto('/refinement/ACME-107');
  await page.locator('#check-scenarios').click();
  await expect(page.locator('#scenario-check li')).not.toHaveCount(0, { timeout: 120_000 });
  await changeTheView(page, (view) => {
    view.refinement.scenarioCheck.outcomes[0] = { ...view.refinement.scenarioCheck.outcomes[0], result: 'unbound', message: 'No binding for the step: Boost is pressed at 18:00' };
    view.refinement.definitionOfReady = view.refinement.definitionOfReady.map((c: { label: string }) => ({ ...c, met: c.label !== 'Every hidden scenario step has a binding' }));
  });
  await page.reload();
  const check = page.locator('#scenario-check');
  await expect(check).toContainText('checks nothing yet: a step has no binding');
  await expect(check).toContainText('No binding for the step: Boost is pressed at 18:00');
  await expect(page.locator('#unbound-help')).toContainText('Write again');
  await expect(page.locator('#unbound-help')).toContainText('Show the example');
  await expect(page.locator('#approval-summary')).toContainText('Not yet: Every hidden scenario step has a binding');
  await expect(page.locator('#approval-goto')).toHaveAttribute('href', '#scenario-check');
});

test('ScenarioCheck_WhenTheFactoryWroteSteps_ShouldShowThemWithTheSeamAndWriteAgain', async ({ page }) => {
  // REQ-qj87 AC5: the demo's bindings know every step of ACME-107, so the factory writes none; Write again asks once more.
  await draftThroughTheApi(page);
  await page.goto('/refinement/ACME-107');
  await page.locator('#check-scenarios').click();
  await expect(page.locator('#generated-steps')).toContainText('bind every step', { timeout: 120_000 });
  const rewrite = page.waitForResponse((r) => r.url().endsWith('/steps/rewrite') && r.request().method() === 'POST');
  await page.locator('#write-steps-again').click();
  expect((await rewrite).ok()).toBe(true);

  // Steps for a new phrase, as the step writer gives them, are changed into the page's view.
  await changeTheView(page, (view) => {
    view.refinement.acceptanceSteps = {
      ...view.refinement.acceptanceSteps,
      seam: ['void Thermostat.PressBoost(TimeOnly at)'],
      files: [{ fileName: 'tests/Acme.Thermostat.Tests/Steps/Generated/ACME107Steps.cs', content: '[Binding]\npublic sealed class ACME107Steps { }\n' }],
    };
  });
  await page.reload();
  const steps = page.locator('#generated-steps');
  await expect(steps).toContainText('void Thermostat.PressBoost(TimeOnly at)');
  await steps.locator('summary').click();
  await expect(steps).toContainText('tests/Acme.Thermostat.Tests/Steps/Generated/ACME107Steps.cs');
  await expect(steps).toContainText('public sealed class ACME107Steps');
});

// REQ-002 AC23 (ADR-0053): the agent writes the rules; the developer takes them or says what to change.
test('Rules_WhenTheDeveloperSaysWhatToChange_ShouldProposeAgainAndTakeAccept', async ({ page }) => {
  // ACME-102 from the demo day starts over, so the chat begins at the idea.
  const started = await (await page.request.post('/api/refinements/ACME-102/start', { headers: write })).json();
  expect((await page.request.post(`/api/refinements/${started.id}/restart`, { headers: write })).ok()).toBe(true);
  await page.goto('/refinement/ACME-102');
  for (let step = 0; step < 2; step++) {
    await page.locator('#send-suggestion').click();
    await expect(page.locator('#pending')).toHaveCount(0);
  }

  const proposal = page.locator('#suggestion .proposal');
  await expect(page.locator('#suggestion-heading')).toHaveText('Proposed rules');
  // The proposal stands in the agent's newest turn, with Accept below it (ADR-0074).
  await expect(page.locator(`${messages}.agent`).last().locator('#suggestion')).toBeVisible();
  await expect(proposal.locator('.tok-keyword').filter({ hasText: /^shall$/ }).first()).toBeVisible();
  // One row per rule, its name apart from its EARS sentence (ADR-0077).
  await expect(proposal.locator('li').first().locator('.proposal-name')).not.toBeEmpty();
  await expect(page.locator('#answer')).toHaveValue('');
  await expect(page.getByLabel('What should change?')).toBeVisible();

  await page.locator('#answer').fill('also warn when the window is open');
  await page.locator('#answer').press('Enter');
  await expect(page.locator(`${messages}.agent`).last()).toContainText('I changed the rules as you asked.');
  await expect(proposal).toContainText('The thermostat shall warn when the window is open');

  const youBefore = await page.locator(`${messages}.you`).count();
  await page.getByRole('button', { name: 'Accept rules' }).click();
  await expect(page.locator(`${messages}.agent`).last()).toContainText('These are the examples I propose');
  // Accepted as they were: a thumbs-up on the rules, no "Looks right." turn (ADR-0077).
  await expect(page.locator(`${messages}.you`)).toHaveCount(youBefore);
  await expect(page.locator(messages).getByText('Looks right.')).toHaveCount(0);
  await expect(page.locator(`${messages}.agent`).nth(-2).locator('.accepted-mark')).toBeVisible();
  // Accepted, the rules are a link in the side column that opens (REQ-002 AC7).
  await page.locator('#agreed-rules summary').click();
  await expect(page.locator('#agreed-rules')).toContainText('The thermostat shall warn when the window is open');
});

// REQ-002 AC36 (ADR-r836): an approved spec becomes a draft again, to chat about it once more.
test('WithdrawApproval_WhenTheSpecIsApproved_ShouldSayWhatItDoesAndAskTheApi', async ({ page }) => {
  await draftThroughTheApi(page);
  // Approving needs a check against today's code; the page is only shown the approved spec.
  await changeTheView(page, (view) => {
    view.refinement.state = 'Approved';
    view.refinement.approvedBy = 'demo.developer';
    view.refinement.approvedAt = new Date().toISOString();
  });
  let withdrawn = false;
  await page.route('**/api/refinements/*/unapprove', async (route: Route) => {
    withdrawn = true;
    await route.fulfill({ json: {} });
  });
  await page.goto('/refinement/ACME-107');
  await expect(page.locator('#withdraw-hint')).toContainText('To chat about the spec again, withdraw the approval');
  await expect(page.locator('#withdraw-hint')).toContainText('The spec comment on ACME-107 stays in Jira');
  await page.getByRole('button', { name: 'Withdraw approval' }).click();
  await expect.poll(() => withdrawn).toBe(true);
});

test('WithdrawApproval_WhenTheApprovalWasWithdrawn_ShouldSaySoAndOfferSendBackButNotDiscard', async ({ page }) => {
  await draftThroughTheApi(page);
  await changeTheView(page, (view) => {
    view.refinement.withdrawnBy = 'demo.developer';
    view.refinement.withdrawnAt = new Date().toISOString();
  });
  await page.goto('/refinement/ACME-107');
  await expect(page.locator('#withdrawn-notice')).toContainText('demo.developer withdrew the approval.');
  await expect(page.locator('#withdrawn-notice')).toContainText('send the draft back');
  await expect(page.locator('#send-back')).toBeVisible();
  await expect(page.locator('#discard')).toHaveCount(0);
  await expect(page.locator('#start-over')).toBeVisible();
});

/**
 * Changes ACME-107's stored view on its way to the page. A refetch the old page started (a change announced on
 * the live feed) is aborted by the reload that follows; its response is gone then and it is left alone, since
 * only the reloaded page's own request needs the changed view.
 */
/** The draft as it is before any check of its current hidden scenarios is stored (REQ-002 AC22, ADR-k99k). */
function withoutACheck(view: RefinementViewJson) {
  view.refinement.scenarioCheck = null;
  view.refinement.definitionOfReady = [
    ...view.refinement.definitionOfReady.filter((c: { label: string }) => !c.label.includes("today's code") && !c.label.includes('binding')),
    { label: "The hidden scenarios are checked against today's code", met: false }
  ];
}

async function changeTheView(page: Page, change: (view: RefinementViewJson) => void) {
  await page.route('**/api/refinements/ACME-107', async (route) => {
    let response: APIResponse;
    let view: RefinementViewJson;
    try {
      response = await route.fetch();
      view = await response.json();
    } catch {
      return;
    }
    change(view);
    await route.fulfill({ response, json: view });
  });
}
