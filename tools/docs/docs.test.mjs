// Tests of the documentation tool (QUAL-008, ADR-0071): node --test tools/docs/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, readdirSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { ALPHABET, adrs, disallowedIds, documents, duplicateIds, isRandomId, kinds, newId, renumberPlan, requirements, rewrite } from './docs.mjs';

const tool = fileURLToPath(new URL('./docs.mjs', import.meta.url));
const { adr, req } = kinds;

/** A `pick` for `newId` that hands out the given IDs, one after the other. */
const picking = (...ids) => {
  const chars = ids.join('').split('');
  return () => ALPHABET.indexOf(chars.shift());
};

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

test('duplicateIds_WhenTwoFilesShareAnId_ShouldNameBoth', () => {
  assert.deepEqual(duplicateIds(['0068-a.md', '0068-b.md', 'k7q2-c.md'], ['REQ-001-x.md']), ['ADR-0068: 0068-a.md, 0068-b.md']);
  assert.deepEqual(duplicateIds(['k7q2-a.md'], ['REQ-m4x9-x.md', 'REQ-m4x9-y.md']), ['REQ-m4x9: REQ-m4x9-x.md, REQ-m4x9-y.md']);
  assert.deepEqual(duplicateIds(['0068-a.md', 'k7q2-b.md'], ['REQ-001-x.md', 'REQ-m4x9-y.md']), []);
});

test('disallowedIds_WhenABranchStillCounts_ShouldNameItsFiles', () => {
  assert.deepEqual(disallowedIds(['0085-a.md', '0086-b.md', 'k7q2-c.md'], ['REQ-040-x.md', 'REQ-041-y.md', 'REQ-m4x9-z.md']).map((p) => p.split(':')[0]),
    ['0086-b.md', 'REQ-041-y.md']);
});

test('isRandomId_WhenGivenIds_ShouldAcceptOnlyFourCharactersOfTheAlphabetWithADigitAndALetter', () => {
  assert.deepEqual(['k7q2', 'm4x9', '2b3c'].map(isRandomId), [true, true, true]);
  assert.deepEqual(['0084', '2345', 'bcdf', 'k7a2', 'k1q2', 'k7q', 'k7q2x', 'K7Q2'].map(isRandomId), [false, false, false, false, false, false, false, false]);
});

test('newId_WhenThePickedIdIsTakenOrNotAllowed_ShouldPickAgain', () => {
  assert.equal(newId(new Set(['k7q2']), picking('bcdf', 'k7q2', 'm4x9')), 'm4x9');
});

test('newId_WhenPickedAThousandTimes_ShouldGiveRandomIds', () => {
  for (let i = 0; i < 1000; i++) assert.ok(isRandomId(newId(new Set())));
});

test('renumberPlan_WhenTheBranchStillCounts_ShouldGiveItsNumberedFilesRandomIds', () => {
  const main = ['0085-x.md', 'r6v5-y.md'];
  const branch = [...main, '0086-close.md', '0087-frame.md', 'k7q2-mine.md'];

  assert.deepEqual(renumberPlan(main, branch, adr, new Set(), picking('m4x9', 'b2c3')), [
    { file: '0086-close.md', renamed: 'm4x9-close.md', from: 'ADR-0086', to: 'ADR-m4x9' },
    { file: '0087-frame.md', renamed: 'b2c3-frame.md', from: 'ADR-0087', to: 'ADR-b2c3' },
  ]);
});

test('renumberPlan_WhenMainHasTheBranchsRandomId_ShouldGiveItAFreshOne', () => {
  assert.deepEqual(renumberPlan(['k7q2-x.md'], ['k7q2-x.md', 'k7q2-mine.md'], adr, new Set(), picking('k7q2', 'm4x9')), [
    { file: 'k7q2-mine.md', renamed: 'm4x9-mine.md', from: 'ADR-k7q2', to: 'ADR-m4x9' },
  ]);
});

test('renumberPlan_WhenTheBranchsIdsAreRandomAndFree_ShouldRenameNothing', () => {
  assert.deepEqual(renumberPlan(['0066-x.md'], ['0066-x.md', 'k7q2-mine.md'], adr), []);
  assert.deepEqual(renumberPlan(['REQ-037-a.md'], ['REQ-037-a.md', 'REQ-m4x9-b.md'], req), []);
});

test('renumberPlan_ForRequirements_ShouldKeepTheRequirementPrefix', () => {
  assert.deepEqual(renumberPlan(['REQ-040-a.md'], ['REQ-040-a.md', 'REQ-041-mine.md'], req, new Set(), picking('m4x9')), [
    { file: 'REQ-041-mine.md', renamed: 'REQ-m4x9-mine.md', from: 'REQ-041', to: 'REQ-m4x9' },
  ]);
});

test('rewrite_WhenIdsChange_ShouldReplaceIdsAndFileNamesButNotLongerIds', () => {
  const plan = [{ file: '0084-close.md', renamed: 'm4x9-close.md', from: 'ADR-0084', to: 'ADR-m4x9' }];
  const text = 'ADR-0084, see [0084-close.md](0084-close.md); ADR-00841 and ADR-0084x stay.';

  assert.equal(rewrite(text, plan), 'ADR-m4x9, see [m4x9-close.md](m4x9-close.md); ADR-00841 and ADR-0084x stay.');
});
