// Tests of the documentation tool (QUAL-008, ADR-0071): node --test tools/docs/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, readdirSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { adrs, documents, duplicateNumbers, renumberPlan, requirements, rewrite } from './docs.mjs';

const tool = fileURLToPath(new URL('./docs.mjs', import.meta.url));
const adr = { digits: 4, prefix: 'ADR-', filePrefix: '' };
const req = { digits: 3, prefix: 'REQ-', filePrefix: 'REQ-' };

test('generate_WhenRun_ShouldWriteOneRowPerAdrAndRequirementWithItsStatus', () => {
  const out = mkdtempSync(path.join(tmpdir(), 'docs-'));
  execFileSync(process.execPath, [tool, 'generate'], { env: { ...process.env, DOCS_OUT: out }, stdio: 'pipe' });

  assert.deepEqual(readdirSync(out).sort(), Object.keys(documents).sort());
  const index = readFileSync(path.join(out, 'adr-index.md'), 'utf8');
  for (const a of adrs()) {
    const rows = index.split('\n').filter((line) => line.startsWith(`| [ADR-${a.id}](../adr/${a.file}) |`));
    assert.equal(rows.length, 1, `ADR-${a.id}`);
    assert.ok(rows[0].endsWith(`| ${a.status} |`), `ADR-${a.id}: ${rows[0]}`);
  }
  const trace = readFileSync(path.join(out, 'traceability.md'), 'utf8');
  for (const r of requirements()) {
    assert.equal(trace.split('\n').filter((line) => line.startsWith(`| [${r.id}](../requirements/functional/${r.file}) | ${r.status} |`)).length, 1, r.id);
  }
});

test('duplicateNumbers_WhenTwoFilesShareANumber_ShouldNameBoth', () => {
  assert.deepEqual(duplicateNumbers(['0068-a.md', '0068-b.md', '0069-c.md'], ['REQ-001-x.md']), ['ADR 0068: 0068-a.md, 0068-b.md']);
  assert.deepEqual(duplicateNumbers(['0068-a.md', '0069-b.md'], ['REQ-001-x.md', 'REQ-002-y.md']), []);
});

test('renumberPlan_WhenMainTookTheBranchsNumbers_ShouldMoveAllOfThemAfterMainInOrder', () => {
  const main = ['0066-x.md', '0067-y.md', '0068-z.md'];
  const branch = [...main.slice(0, 2), '0068-close.md', '0069-frame.md'];

  assert.deepEqual(renumberPlan(main, branch, adr), [
    { file: '0068-close.md', renamed: '0069-close.md', from: 'ADR-0068', to: 'ADR-0069' },
    { file: '0069-frame.md', renamed: '0070-frame.md', from: 'ADR-0069', to: 'ADR-0070' },
  ]);
});

test('renumberPlan_WhenTheBranchsNumbersAreFree_ShouldRenameNothing', () => {
  assert.deepEqual(renumberPlan(['0066-x.md'], ['0066-x.md', '0067-mine.md'], adr), []);
  assert.deepEqual(renumberPlan(['REQ-037-a.md'], ['REQ-037-a.md', 'REQ-038-b.md'], req), []);
});

test('renumberPlan_ForRequirements_ShouldKeepTheRequirementPrefix', () => {
  assert.deepEqual(renumberPlan(['REQ-038-a.md'], ['REQ-038-mine.md'], req), [
    { file: 'REQ-038-mine.md', renamed: 'REQ-039-mine.md', from: 'REQ-038', to: 'REQ-039' },
  ]);
});

test('rewrite_WhenNumbersShiftByOne_ShouldNotChainTheReplacements', () => {
  const plan = renumberPlan(['0068-z.md'], ['0068-close.md', '0069-frame.md'], adr);
  const text = 'ADR-0068 and ADR-0069, see [0068-close.md](0068-close.md); ADR-00681 stays.';

  assert.equal(rewrite(text, plan), 'ADR-0069 and ADR-0070, see [0069-close.md](0069-close.md); ADR-00681 stays.');
});
