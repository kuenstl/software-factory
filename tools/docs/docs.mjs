#!/usr/bin/env node
// Documentation indexes (QUAL-008, ADR-0061).
//
//   node tools/docs/docs.mjs generate        rewrite the generated tables
//   node tools/docs/docs.mjs check           fail when a generated table is stale (CI)
//   node tools/docs/docs.mjs new adr "Title" create the next ADR from the template
//   node tools/docs/docs.mjs new req "Title" create the next requirement from the template
//
// The ADR and requirement files are the only source. The index tables in
// docs/adr/README.md, arc42 §9, functional-requirements.md, the functional part of
// traceability.md and the list in api-notes.md sit between BEGIN/END generated markers and are never edited by hand,
// so two branches that add an ADR or a requirement touch different files only.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const adrDir = path.join(root, 'docs', 'adr');
const reqDir = path.join(root, 'docs', 'requirements', 'functional');
const targets = {
  adrIndex: path.join(adrDir, 'README.md'),
  adrLog: path.join(root, 'docs', 'architecture', 'arc42', '09-architecture-decisions.md'),
  reqIndex: path.join(root, 'docs', 'requirements', 'functional-requirements.md'),
  trace: path.join(root, 'docs', 'requirements', 'traceability.md'),
  apiNotes: path.join(root, 'docs', 'api-notes.md'),
};
const begin = (name) => `<!-- BEGIN generated: ${name} (node tools/docs/docs.mjs generate) -->`;
const end = (name) => `<!-- END generated: ${name} -->`;

const read = (file) => readFileSync(file, 'utf8').replace(/\r\n/g, '\n');
const field = (text, name) => text.match(new RegExp(`^- \\*\\*${name}:\\*\\*[ \\t]*(.+)$`, 'm'))?.[1].trim();

function adrs() {
  return readdirSync(adrDir).filter((f) => /^\d{4}-.+\.md$/.test(f)).sort().map((file) => {
    const text = read(path.join(adrDir, file));
    const title = text.match(/^# ADR-\d{4}: (.+)$/m)?.[1].trim();
    if (!title) throw new Error(`${file}: no "# ADR-NNNN: Title" heading`);
    return { id: file.slice(0, 4), file, title, status: field(text, 'Status'), date: field(text, 'Date') };
  });
}

function requirements() {
  return readdirSync(reqDir).filter((f) => /^REQ-\d{3}-.+\.md$/.test(f)).sort().map((file) => {
    const text = read(path.join(reqDir, file));
    const title = text.match(/^## REQ-\d{3}: (.+)$/m)?.[1].trim();
    if (!title) throw new Error(`${file}: no "## REQ-NNN: Title" heading`);
    const trace = (name) => field(text, name) ?? '—';
    return {
      id: file.slice(0, 7), file, title, status: field(text, 'Status'), milestone: field(text, 'Milestone'),
      gherkin: trace('Gherkin'), tests: trace('Tests'), implementation: trace('Implementation'),
    };
  });
}

function apiNotes() {
  const dir = path.join(root, 'docs', 'api-notes');
  return readdirSync(dir).filter((f) => f.endsWith('.md')).sort().map((file) => {
    const title = read(path.join(dir, file)).match(/^# (.+)$/m)?.[1].trim();
    if (!title) throw new Error(`api-notes/${file}: no "# Title" heading`);
    return { file, title };
  });
}

const tables = {
  apiNotes: () => ['| Notes | File |', '| --- | --- |', ...apiNotes().map((n) => `| ${n.title} | [${n.file}](api-notes/${n.file}) |`)],
  adrIndex: () => [
    '| ADR | Title | Status |', '| --- | --- | --- |',
    ...adrs().map((a) => `| [ADR-${a.id}](${a.file}) | ${a.title} | ${a.status} |`),
  ],
  adrLog: () => [
    '| ADR | Title | Status | Date |', '| --- | --- | --- | --- |',
    ...adrs().map((a) => `| [ADR-${a.id}](../../adr/${a.file}) | ${a.title} | ${a.status} | ${a.date} |`),
  ],
  reqIndex: () => [
    '| Requirement | Title | Status | Milestone |', '| --- | --- | --- | --- |',
    ...requirements().map((r) => `| [${r.id}](functional/${r.file}) | ${r.title} | ${r.status} | ${r.milestone} |`),
  ],
  trace: () => [
    '| Requirement | Status | Gherkin feature | Tests | Implementation |', '| --- | --- | --- | --- | --- |',
    ...requirements().map((r) => `| [${r.id}](functional/${r.file}) | ${r.status} | ${r.gherkin} | ${r.tests} | ${r.implementation} |`),
  ],
};

function render(name) {
  const file = targets[name];
  const text = read(file);
  const [b, e] = [begin(name), end(name)];
  const from = text.indexOf(b);
  const to = text.indexOf(e);
  if (from < 0 || to < from) throw new Error(`${path.relative(root, file)}: missing "${b}" ... "${e}"`);
  return { file, current: text, next: `${text.slice(0, from + b.length)}\n${tables[name]().join('\n')}\n${text.slice(to)}` };
}

/** Two branches can each take the next number; the later one renames its file. */
function duplicateNumbers() {
  const twice = [];
  for (const [kind, files] of [['ADR', adrs().map((a) => [a.id, a.file])], ['REQ', requirements().map((r) => [r.id, r.file])]]) {
    const seen = new Map();
    for (const [id, file] of files) seen.set(id, [...(seen.get(id) ?? []), file]);
    for (const [id, names] of seen) if (names.length > 1) twice.push(`${kind} ${id}: ${names.join(', ')}`);
  }
  return twice;
}

function generate(checkOnly) {
  const twice = duplicateNumbers();
  if (twice.length) {
    console.error(`Number used twice; rename the newer file and its references:\n  ${twice.join('\n  ')}`);
    process.exit(1);
  }

  const stale = [];
  for (const name of Object.keys(targets)) {
    const { file, current, next } = render(name);
    if (current === next) continue;
    stale.push(path.relative(root, file));
    if (!checkOnly) writeFileSync(file, next);
  }
  if (checkOnly && stale.length) {
    console.error(`Stale generated tables (run: node tools/docs/docs.mjs generate):\n  ${stale.join('\n  ')}`);
    process.exit(1);
  }
  console.log(checkOnly ? 'Generated tables are current.' : stale.length ? `Updated: ${stale.join(', ')}` : 'Nothing to update.');
}

/** Highest number in the working tree and on origin/main, so a branch does not reuse a number main already took. */
function nextNumber(kind) {
  const [dir, pattern] = kind === 'adr' ? ['docs/adr', /^(\d{4})-/] : ['docs/requirements/functional', /^REQ-(\d{3})-/];
  const names = readdirSync(path.join(root, dir));
  for (const ref of ['origin/main', 'main']) {
    try {
      names.push(...execFileSync('git', ['ls-tree', '--name-only', ref, `${dir}/`], { cwd: root, stdio: ['ignore', 'pipe', 'ignore'] })
        .toString().split('\n').map((n) => path.basename(n)));
      break;
    } catch { /* ref not available: use the working tree only */ }
  }
  const used = names.map((n) => Number(n.match(pattern)?.[1])).filter(Number.isFinite);
  return Math.max(0, ...used) + 1;
}

function create(kind, title) {
  if (!title) throw new Error('Give a title: node tools/docs/docs.mjs new adr "Title"');
  const slug = title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '');
  const number = nextNumber(kind);
  const today = new Date().toISOString().slice(0, 10);
  let file, body;
  if (kind === 'adr') {
    const id = String(number).padStart(4, '0');
    file = path.join(adrDir, `${id}-${slug}.md`);
    body = read(path.join(adrDir, 'template.md')).replace('ADR-NNNN: Title', `ADR-${id}: ${title}`).replace('YYYY-MM-DD', today)
      .replace('Proposed <!-- Proposed | Accepted | Superseded by ADR-NNNN -->', 'Proposed');
  } else {
    const id = `REQ-${String(number).padStart(3, '0')}`;
    file = path.join(reqDir, `${id}-${slug}.md`);
    body = read(path.join(root, 'templates', 'requirement-template.md')).replace(/REQ-###|REQ-NNN/g, id);
    body = body.replace(/^(## REQ-\d{3}:).*$/m, `$1 ${title}`);
  }
  if (existsSync(file)) throw new Error(`${file} exists`);
  mkdirSync(path.dirname(file), { recursive: true });
  writeFileSync(file, body);
  generate(false);
  console.log(`Created ${path.relative(root, file)}`);
}

const [command, kind, title] = process.argv.slice(2);
try {
  if (command === 'generate') generate(false);
  else if (command === 'check') generate(true);
  else if (command === 'new' && (kind === 'adr' || kind === 'req')) create(kind, title);
  else { console.error('Usage: docs.mjs generate | check | new adr|req "Title"'); process.exit(2); }
} catch (error) {
  console.error(error.message);
  process.exit(1);
}
