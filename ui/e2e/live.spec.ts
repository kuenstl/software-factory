import { expect, test } from './fixtures.ts';

// Live updates (REQ-030): an open page shows a change made elsewhere without a reload.
// ACME-105 and ACME-106: tickets the other specs leave alone.

const write = { 'X-Factory-Request': '1' };

test('AuditLog_WhenSomeoneElseStartsARefinement_ShouldShowTheEntryWithoutAReload', async ({ page }) => {
  await page.goto('/audit');
  await expect(page.locator('#live')).toHaveText('Live');
  await expect(page.locator('#audit')).not.toContainText('ACME-105');

  // Another person, another client: a write the page did not make.
  const response = await page.request.post('/api/refinements/ACME-105/start', { headers: write });
  expect(response.ok()).toBe(true);

  await expect(page.locator('#audit tbody tr').first()).toContainText('refinement.start');
  await expect(page.locator('#audit tbody tr').first()).toContainText('ACME-105');
});

test('RefinementChat_WhenAnotherRefinementChanges_ShouldKeepTheTypedAnswer', async ({ page, context }) => {
  const started = await page.request.post('/api/refinements/ACME-106/start', { headers: write });
  expect(started.ok()).toBe(true);
  await page.goto('/refinement/ACME-106');
  await expect(page.locator('#live')).toHaveText('Live');
  await page.locator('#answer').fill('my own words');

  // A second tab proves the change was announced before the first is checked.
  const audit = await context.newPage();
  await audit.goto('/audit');
  await expect(audit.locator('#live')).toHaveText('Live');
  const other = await page.request.post('/api/refinements/ACME-105/start', { headers: write });
  expect(other.ok()).toBe(true);
  const restarted = await page.request.post(`/api/refinements/${(await other.json()).id}/restart`, { headers: write });
  expect(restarted.ok()).toBe(true);
  await expect(audit.locator('#audit tbody tr').first()).toContainText('refinement.restart');

  await expect(page.locator('#answer')).toHaveValue('my own words');
});

test('Navigation_WhenARefinementIsApprovedElsewhere_ShouldUpdateTheCounts', async ({ page }) => {
  await page.goto('/');
  await expect(page.locator('#live')).toHaveText('Live');
  const nav = page.getByRole('navigation', { name: 'Main' });
  const plan = nav.getByRole('link', { name: /^Plan/ }).locator('.count');
  const before = Number(await plan.textContent());

  // An approved spec without a run is a "Plan a run" item of the Plan stage.
  const refinement = (await (await page.request.post('/api/refinements/ACME-105/start', { headers: write })).json()) as {
    id: number;
    step: string;
    suggestion: string;
    spec: string;
    subTasks: { summary: string; description: string }[];
  };
  let current = refinement;
  while (current.step !== 'Done') {
    const reply = await page.request.post(`/api/refinements/${current.id}/reply`, { headers: write, data: { answer: current.suggestion } });
    current = (await reply.json()).refinement;
  }
  // ACME-105 keeps its behaviour: a refactoring, checked against today's code before approval (ADR-k99k).
  const draft = { spec: current.spec, subTasks: current.subTasks.map((t) => ({ summary: t.summary, description: t.description })), refactoring: true };
  expect((await page.request.put(`/api/refinements/${current.id}/draft`, { headers: write, data: draft })).ok()).toBe(true);
  expect((await page.request.post(`/api/refinements/${current.id}/scenario-check`, { headers: write, timeout: 120_000 })).ok()).toBe(true);
  expect((await page.request.post(`/api/refinements/${current.id}/approve`, { headers: write })).ok()).toBe(true);

  await expect(plan).toHaveText(String(before + 1));
});
