import { expect, test } from './fixtures.ts';

// The audit log's layout (REQ-009 AC3, ADR-p4fh): never wider than its panel, actions on one line.
// The entries are given on their way to the page: the demo writes none this long.

const entries = [
  {
    id: 2,
    at: '2026-12-12T20:56:00Z',
    actor: 'michael-work',
    action: 'refinement.scenario-check',
    target: 'new feature 4',
    details: 'refinement 4: 0 of 5 hidden scenarios pass on 58308e40da3cee7b10ac4b975fcb61e8b19cbca8'
  },
  {
    id: 1,
    at: '2026-12-12T20:56:00Z',
    actor: 'michael-work',
    action: 'refinement.steps',
    target: 'new feature 4',
    details:
      'refinement 4: tests/Acme.Thermostat.Tests/Steps/Generated/Refinement4Steps.cs; code seam: public void Acme.Thermostat.Thermostat.PressBoost(DateTimeOffset at); public double Acme.Thermostat.Thermostat.EffectiveTarget(DateTimeOffset at)'
  }
];

test('AuditLog_WhenDetailsHoldLongPaths_ShouldFitThePanelWithEveryActionOnOneLine', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 900 });
  await page.route('**/api/audit*', (route) => route.fulfill({ json: { entries, limit: 200, older: null } }));
  await page.goto('/audit');

  const wrap = page.locator('.table-wrap');
  await expect(page.locator('#audit tbody tr')).toHaveCount(2);
  const { scrollWidth, clientWidth } = await wrap.evaluate((e) => ({ scrollWidth: e.scrollWidth, clientWidth: e.clientWidth }));
  expect(scrollWidth).toBeLessThanOrEqual(clientWidth);

  const action = page.locator('#audit tbody tr').first().locator('.action code');
  await expect(action).toHaveText('refinement.scenario-check');
  const box = await action.boundingBox();
  const fontSize = await action.evaluate((e) => parseFloat(getComputedStyle(e).fontSize));
  expect(box!.height, 'one line').toBeLessThan(fontSize * 2);
  await expect(page.locator('#audit tbody tr').first().locator('.target')).toHaveText('new feature 4');
});
