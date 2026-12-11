import { expect, test } from './fixtures.ts';

// Context for the refinement chat and new features (REQ-037). ACME-108 is a ticket the other specs
// leave alone; the new feature is the last thing the run creates (this file runs last).
test.describe.configure({ mode: 'serial' });

const contextItems = '#context > li';

test('RefinementContext_WhenAnIssueIsNamedAndAFileDropped_ShouldListThemAndAskAgain', async ({ page }) => {
  await page.goto('/refinement/ACME-108');
  await page.getByRole('button', { name: 'Start refinement' }).click();
  await expect(page.getByRole('log', { name: 'Conversation' })).toContainText('what does this ticket change?');
  await expect(page.getByLabel('Add a Jira or GitHub issue')).toHaveCount(0);

  // An issue named in the answer joins the context when it is sent (REQ-037 AC12); ACME-999 does not exist.
  await page.locator('#answer').fill('Bring the battery warning of ACME-103 here, but not ACME-999.');
  await expect(page.locator('#named')).toHaveText('Looks up ACME-103, ACME-999 when sent; what exists joins the context.');
  await page.locator('#answer').press('Enter');
  await expect(page.locator(contextItems)).toHaveCount(1);
  await expect(page.locator(contextItems).first()).toContainText('Warn when the battery is low');
  await expect(page.getByRole('log', { name: 'Conversation' })).toContainText('I added Jira ACME-103 to the context.');

  // A file dropped on the chat joins the context too (REQ-037 AC1).
  const files = await page.evaluateHandle(() => {
    const data = new DataTransfer();
    data.items.add(new File(['# Retro\nKeep it short.'], 'notes.md', { type: 'text/markdown' }));
    return data;
  });
  await page.dispatchEvent('#messages', 'dragenter', { dataTransfer: files });
  await expect(page.locator('.drop-target')).toBeVisible();
  await page.dispatchEvent('#messages', 'drop', { dataTransfer: files });
  await expect(page.locator('.drop-target')).toHaveCount(0);
  await expect(page.locator(contextItems)).toHaveCount(2);
  await expect(page.locator(contextItems).nth(1)).toContainText('notes.md');
});

test('RefinementContext_WhenRefusedOrRemoved_ShouldSayWhyAndDropTheItem', async ({ page }) => {
  await page.goto('/refinement/ACME-108');

  await page.locator('#context-file').setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: Buffer.from([0x89, 0x50, 0x00, 0x00]) });
  await expect(page.getByRole('alert')).toContainText('not a text file');

  await page.getByRole('button', { name: 'Remove File notes.md' }).click();
  await expect(page.locator(contextItems)).toHaveCount(1);
});

test('RefinementContext_WhenAPdfIsAdded_ShouldAddItsTextAndRefuseAnOldWordFile', async ({ page }) => {
  await page.goto('/refinement/ACME-108');
  await page.locator('#context-file').setInputFiles({ name: 'limits.pdf', mimeType: 'application/pdf', buffer: pdf('Targets stay between 5 and 30 degrees') });
  await expect(page.locator(contextItems)).toHaveCount(2);
  await expect(page.locator(contextItems).nth(1)).toContainText('limits.pdf');

  await page.locator('#context-file').setInputFiles({ name: 'old.doc', mimeType: 'application/msword', buffer: Buffer.from([0xd0, 0xcf, 0x11, 0xe0]) });
  await expect(page.getByRole('alert')).toContainText('old Word format');
  await expect(page.locator(contextItems)).toHaveCount(2);
});

/** A one-page PDF with a line of text in Helvetica, with a correct cross-reference table. */
function pdf(text: string): Buffer {
  const stream = `BT /F1 12 Tf 40 780 Td (${text}) Tj ET`;
  const objects = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
    `<< /Length ${stream.length} >>\nstream\n${stream}\nendstream`
  ];
  let body = '%PDF-1.4\n';
  const offsets = objects.map((object, i) => {
    const offset = body.length;
    body += `${i + 1} 0 obj\n${object}\nendobj\n`;
    return offset;
  });
  const xref = body.length;
  body += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
  body += offsets.map((offset) => `${String(offset).padStart(10, '0')} 00000 n \n`).join('');
  body += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`;
  return Buffer.from(body, 'latin1');
}

test('NewFeature_WhenRefinedAndApproved_ShouldBeCreatedInJira', async ({ page }) => {
  await page.goto('/refinement');
  await page.getByRole('link', { name: 'New feature' }).click();

  // No form: the chat starts with the first message, and the agent names the feature from its idea (ADR-0056).
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('New feature');
  await page.locator('#answer').fill('Keep pipes from freezing while the residents are away.');
  await page.locator('#answer').press('Enter');

  await expect(page).toHaveURL(/\/refinement\/new\/\d+$/);
  await expect(page.locator('#feature-name-lead')).toHaveText('Named once the idea is agreed');
  await expect(page.locator('#answer')).toHaveValue('Keep pipes from freezing while the residents are away.');

  // Four steps for one rule: idea, why, then the rules and examples the agent writes (ADR-0048, ADR-0053).
  for (let turn = 0; turn < 2; turn++) {
    await expect(page.getByRole('button', { name: 'Send', exact: true })).toBeEnabled();
    await page.locator('#answer').press('Enter');
    await expect(page.locator('#pending')).toHaveCount(0);
  }

  for (let turn = 0; turn < 2; turn++) {
    await page.getByRole('button', { name: 'Looks right' }).click();
    await expect(page.locator('#pending')).toHaveCount(0);
  }

  await expect(page.locator('#feature-name-lead')).toHaveText('Keep pipes from freezing while the residents');

  // In the draft no answer is asked for: an issue is named in the context column instead (REQ-037 AC12).
  await page.getByLabel('Name an issue').fill('see ACME-103');
  await page.getByRole('button', { name: 'Add', exact: true }).click();
  await expect(page.locator(contextItems)).toHaveCount(1);
  await expect(page.getByLabel('Name an issue')).toHaveValue('');

  // The name is the developer's to change; approving saves it with the draft (REQ-037 AC14).
  await page.locator('#feature-name').fill('Frost protection');
  await expect(page.locator('#ready .state.bad')).toHaveCount(0);
  await page.getByRole('button', { name: 'Approve and create in Jira' }).click();
  await expect(page.locator('.notice')).toContainText('Written to Jira: the new issue ACME-');

  await page.goto('/refinement');
  await expect(page.locator('#new-features')).toHaveCount(0);
  await expect(page.locator('#refinements')).toContainText('Frost protection');
});
