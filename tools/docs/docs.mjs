#!/usr/bin/env node
// Documentation indexes and IDs (QUAL-008, ADR-0061, ADR-0071, ADR-4gnq).
//
//   node tools/docs/docs.mjs generate        write the index tables to docs/generated/ (not committed)
//   node tools/docs/docs.mjs check           fail on a file the tables cannot read, or an ID used twice or not allowed (CI)
//   node tools/docs/docs.mjs new adr "Title" create an ADR with a fresh random ID from the template
//   node tools/docs/docs.mjs new req "Title" create a requirement with a fresh random ID from the template
//   node tools/docs/docs.mjs renumber        give this branch's numbered or clashing ADRs and requirements fresh IDs
//
// New IDs are four random characters (ADR-k7q2, REQ-m4x9), so parallel branches never take the same
// one. The numbers handed out before (up to ADR-0085 and REQ-040) stay as they are (ADR-4gnq).
//
// The ADR, requirement and API-notes files are the only source. The tables (ADR index, arc42 §9
// decision log, requirements index, functional traceability, API-notes list) are generated into
// docs/generated/, which git ignores: no two branches ever edit the same table (ADR-0071).
import { execFileSync } from 'node:child_process';
import { randomInt } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, readdirSync, renameSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const adrDir = path.join(root, 'docs', 'adr');
const reqDir = path.join(root, 'docs', 'requirements', 'functional');
const apiDir = path.join(root, 'docs', 'api-notes');
/** Where `generate` writes; `DOCS_OUT` moves it (the tool's own tests). */
const outDir = process.env.DOCS_OUT ? path.resolve(process.env.DOCS_OUT) : path.join(root, 'docs', 'generated');

const read = (file) => readFileSync(file, 'utf8').replace(/\r\n/g, '\n');
const field = (text, name) => text.match(new RegExp(`^- \\*\\*${name}:\\*\\*[ \\t]*(.+)$`, 'm'))?.[1].trim();

/**
 * The two kinds of numbered documents. `id` reads the ID from a file name (`0071` from
 * `0071-….md`, `REQ-k7q2` from `REQ-k7q2-….md`); `last` is the last number handed out before
 * IDs became random (ADR-4gnq): a higher number is a branch that still counts.
 */
export const kinds = {
  adr: { rel: 'docs/adr', prefix: 'ADR-', filePrefix: '', file: /^([0-9a-z]{4})-.+\.md$/, digits: 4, last: 85 },
  req: { rel: 'docs/requirements/functional', prefix: 'REQ-', filePrefix: 'REQ-', file: /^REQ-([0-9a-z]{4}|\d{3})-.+\.md$/, digits: 3, last: 40 },
};

/** The ID part of a document's file name (`0071`, `k7q2`, `040`), or undefined for any other file. */
export const fileId = (kind, name) => kind.file.exec(name)?.[1];

/** Characters of a new ID: digits and consonants, without 0, 1 and l, which read like each other or like o. No vowels, so no ID spells a word. */
export const ALPHABET = '23456789bcdfghjkmnpqrstvwxyz';

/** Whether `id` is a random ID as `newId` makes them: four characters of the alphabet, at least one digit and one letter. */
export function isRandomId(id) {
  return id.length === 4 && [...id].every((c) => ALPHABET.includes(c)) && /\d/.test(id) && /[a-z]/.test(id);
}

/** A random ID that is not in `taken`; `pick(n)` gives a number below n (crypto by default, fixed in tests). */
export function newId(taken, pick = randomInt) {
  for (;;) {
    const id = Array.from({ length: 4 }, () => ALPHABET[pick(ALPHABET.length)]).join('');
    if (isRandomId(id) && !taken.has(id)) return id;
  }
}

/** Old numbers first, by number; then random IDs, by date and ID: the order they were written in. */
const byAge = (a, b) => {
  const [na, nb] = [/^\d+$/.test(a.key), /^\d+$/.test(b.key)];
  if (na !== nb) return na ? -1 : 1;
  return na ? Number(a.key) - Number(b.key) : `${a.date ?? ''}${a.key}`.localeCompare(`${b.date ?? ''}${b.key}`);
};

export function adrs(dir = adrDir) {
  return readdirSync(dir).filter((f) => kinds.adr.file.test(f)).map((file) => {
    const text = read(path.join(dir, file));
    const heading = text.match(/^# ADR-([0-9a-z]{4}): (.+)$/m);
    const id = fileId(kinds.adr, file);
    if (!heading) throw new Error(`${file}: no "# ADR-${id}: Title" heading`);
    if (heading[1] !== id) throw new Error(`${file}: the heading says ADR-${heading[1]}`);
    return { id, key: id, file, title: heading[2].trim(), status: field(text, 'Status'), date: field(text, 'Date') };
  }).sort(byAge);
}

export function requirements(dir = reqDir) {
  return readdirSync(dir).filter((f) => kinds.req.file.test(f)).map((file) => {
    const text = read(path.join(dir, file));
    const heading = text.match(/^## (REQ-(?:[0-9a-z]{4}|\d{3})): (.+)$/m);
    const key = fileId(kinds.req, file);
    const id = `REQ-${key}`;
    if (!heading) throw new Error(`${file}: no "## ${id}: Title" heading`);
    if (heading[1] !== id) throw new Error(`${file}: the heading says ${heading[1]}`);
    const trace = (name) => field(text, name) ?? '—';
    return {
      id, key, file, title: heading[2].trim(), status: field(text, 'Status'), milestone: field(text, 'Milestone'),
      gherkin: trace('Gherkin'), tests: trace('Tests'), implementation: trace('Implementation'),
    };
  }).sort(byAge);
}

function apiNotes() {
  return readdirSync(apiDir).filter((f) => f.endsWith('.md')).sort().map((file) => {
    const title = read(path.join(apiDir, file)).match(/^# (.+)$/m)?.[1].trim();
    if (!title) throw new Error(`api-notes/${file}: no "# Title" heading`);
    return { file, title };
  });
}

const notice = 'Generated by `node tools/docs/docs.mjs generate` from the files it links to (ADR-0071). Not committed: never edit it.';

/** The generated documents: file name in docs/generated/, heading, table. Links are relative to docs/generated/. */
export const documents = {
  'adr-index.md': () => ['# Architecture decision records', '| ADR | Title | Status |', '| --- | --- | --- |',
    ...adrs().map((a) => `| [ADR-${a.id}](../adr/${a.file}) | ${a.title} | ${a.status} |`)],
  'decision-log.md': () => ['# Decision log (arc42 §9)', '| ADR | Title | Status | Date |', '| --- | --- | --- | --- |',
    ...adrs().map((a) => `| [ADR-${a.id}](../adr/${a.file}) | ${a.title} | ${a.status} | ${a.date} |`)],
  'requirements-index.md': () => ['# Functional requirements', '| Requirement | Title | Status | Milestone |', '| --- | --- | --- | --- |',
    ...requirements().map((r) => `| [${r.id}](../requirements/functional/${r.file}) | ${r.title} | ${r.status} | ${r.milestone} |`)],
  'traceability.md': () => ['# Traceability of the functional requirements', '| Requirement | Status | Gherkin feature | Tests | Implementation |',
    '| --- | --- | --- | --- | --- |',
    ...requirements().map((r) => `| [${r.id}](../requirements/functional/${r.file}) | ${r.status} | ${r.gherkin} | ${r.tests} | ${r.implementation} |`)],
  'api-notes.md': () => ['# API notes', '| Notes | File |', '| --- | --- |', ...apiNotes().map((n) => `| ${n.title} | [${n.file}](../api-notes/${n.file}) |`)],
};

/** IDs used by two files: two branches each took the same one. */
export function duplicateIds(adrFiles, reqFiles) {
  const twice = [];
  for (const [kind, files] of [[kinds.adr, adrFiles], [kinds.req, reqFiles]]) {
    const seen = new Map();
    for (const file of files) seen.set(fileId(kind, file), [...(seen.get(fileId(kind, file)) ?? []), file]);
    for (const [id, names] of seen) if (names.length > 1) twice.push(`${kind.prefix}${id}: ${names.join(', ')}`);
  }
  return twice;
}

/**
 * Files whose ID is neither one of the old numbers nor a random ID: a number after the last one
 * handed out comes from a branch that still counts (ADR-4gnq).
 */
export function disallowedIds(adrFiles, reqFiles) {
  const wrong = [];
  for (const [kind, files] of [[kinds.adr, adrFiles], [kinds.req, reqFiles]]) {
    for (const file of files) {
      const id = fileId(kind, file);
      const oldNumber = id.length === kind.digits && /^\d+$/.test(id) && Number(id) <= kind.last;
      if (!oldNumber && !isRandomId(id)) wrong.push(`${file}: new ${kind.prefix}IDs are random, numbers ended at ${kind.prefix}${String(kind.last).padStart(kind.digits, '0')}`);
    }
  }
  return wrong;
}

function check() {
  const [adrList, reqList] = [adrs(), requirements()];
  apiNotes();
  const [adrFiles, reqFiles] = [adrList.map((a) => a.file), reqList.map((r) => r.file)];
  const problems = [...duplicateIds(adrFiles, reqFiles), ...disallowedIds(adrFiles, reqFiles)];
  if (problems.length) {
    console.error(`ID used twice or not allowed; run: node tools/docs/docs.mjs renumber\n  ${problems.join('\n  ')}`);
    process.exit(1);
  }
  const ids = new Set(adrList.map((a) => a.id));
  const superseding = (a) => a.status?.match(/^Superseded by ADR-([0-9a-z]{4})/)?.[1];
  const dangling = adrList.filter((a) => superseding(a) && !ids.has(superseding(a)));
  if (dangling.length) {
    console.error(`Superseded by an ADR that does not exist:\n  ${dangling.map((a) => `${a.file}: ${a.status}`).join('\n  ')}`);
    process.exit(1);
  }
  console.log(`${adrList.length} ADRs and ${reqList.length} requirements read; no ID is used twice.`);
}

function generate() {
  check();
  mkdirSync(outDir, { recursive: true });
  for (const [name, lines] of Object.entries(documents)) {
    const [heading, ...table] = lines();
    writeFileSync(path.join(outDir, name), `${heading}\n\n${notice}\n\n${table.join('\n')}\n`);
  }
  console.log(`Wrote ${Object.keys(documents).length} tables to ${path.relative(root, outDir) || outDir}.`);
}

function git(...args) {
  return execFileSync('git', args, { cwd: root, stdio: ['ignore', 'pipe', 'ignore'] }).toString();
}

/** File names on origin/main (or main), or null when neither is there. */
function mainNames(dir) {
  for (const ref of ['origin/main', 'main']) {
    try {
      return git('ls-tree', '--name-only', ref, `${dir}/`).split('\n').filter(Boolean).map((n) => path.basename(n));
    } catch { /* try the next ref */ }
  }
  return null;
}

/** The IDs in the working tree and on origin/main, so a new one is taken by neither. */
function takenIds(kind) {
  const names = [...readdirSync(path.join(root, kind.rel)), ...(mainNames(kind.rel) ?? [])];
  return new Set(names.map((n) => fileId(kind, n)).filter(Boolean));
}

function create(kind, title) {
  if (!title) throw new Error('Give a title: node tools/docs/docs.mjs new adr "Title"');
  const slug = title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '');
  const key = newId(takenIds(kinds[kind]));
  const today = new Date().toISOString().slice(0, 10);
  let file, body;
  if (kind === 'adr') {
    const id = key;
    file = path.join(adrDir, `${id}-${slug}.md`);
    body = read(path.join(adrDir, 'template.md')).replace('ADR-NNNN: Title', `ADR-${id}: ${title}`).replace('YYYY-MM-DD', today)
      .replace('Proposed <!-- Proposed | Accepted | Superseded by ADR-NNNN -->', 'Proposed');
  } else {
    const id = `REQ-${key}`;
    file = path.join(reqDir, `${id}-${slug}.md`);
    body = read(path.join(root, 'templates', 'requirement-template.md')).replace(/^## REQ-NNN: Title$/m, `## ${id}: ${title}`);
  }
  if (existsSync(file)) throw new Error(`${file} exists`);
  mkdirSync(path.dirname(file), { recursive: true });
  writeFileSync(file, body);
  console.log(`Created ${path.relative(root, file)}`);
}

/**
 * The renames that give this branch's own files fresh IDs: each one with a number (a branch that
 * still counts, ADR-4gnq) or with an ID a file on main already has. `taken` holds every ID in use;
 * `pick` is passed to `newId`.
 */
export function renumberPlan(mainFiles, branchFiles, kind, taken = new Set(), pick = randomInt) {
  const used = new Set([...taken, ...mainFiles.map((f) => fileId(kind, f)), ...branchFiles.map((f) => fileId(kind, f))]);
  const onMain = new Set(mainFiles.map((f) => fileId(kind, f)));
  return branchFiles.filter((f) => !mainFiles.includes(f)).sort().flatMap((file) => {
    const id = fileId(kind, file);
    if (isRandomId(id) && !onMain.has(id)) return [];
    const to = newId(used, pick);
    used.add(to);
    const head = kind.filePrefix + id;
    return [{ file, renamed: `${kind.filePrefix}${to}${file.slice(head.length)}`, from: `${kind.prefix}${id}`, to: `${kind.prefix}${to}` }];
  });
}

/** Replaces every old ID and file name with its new one in one pass, so 0068→0069 and 0069→0070 never chain. */
export function rewrite(text, plan) {
  const pairs = plan.flatMap((r) => [[r.file, r.renamed], [r.from, r.to]]);
  if (!pairs.length) return text;
  const escape = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const pattern = new RegExp(pairs.map(([from]) => `${escape(from)}(?![0-9a-z])`).join('|'), 'g');
  const map = new Map(pairs);
  return text.replace(pattern, (match) => map.get(match));
}

function renumber() {
  const plan = [];
  for (const kind of Object.values(kinds)) {
    const onMain = mainNames(kind.rel);
    if (!onMain) throw new Error('Neither origin/main nor main is there: run git fetch origin main');
    const here = readdirSync(path.join(root, kind.rel)).filter((f) => kind.file.test(f));
    plan.push(...renumberPlan(onMain.filter((f) => kind.file.test(f)), here, kind).map((r) => ({ ...r, dir: kind.rel })));
  }
  if (!plan.length) {
    console.log('Nothing to renumber: every new ADR and requirement here has a random ID main does not have.');
    return;
  }

  // The branch's own changes: committed since it left main, and not yet committed.
  const base = git('merge-base', 'HEAD', 'origin/main').trim();
  const changed = new Set([...git('diff', '--name-only', base).split('\n'), ...git('ls-files', '--others', '--exclude-standard').split('\n')]
    .filter((f) => f && existsSync(path.join(root, f))));
  for (const r of plan) {
    renameSync(path.join(root, r.dir, r.file), path.join(root, r.dir, r.renamed));
    changed.delete(`${r.dir}/${r.file}`);
    changed.add(`${r.dir}/${r.renamed}`);
  }
  const touched = [];
  for (const file of changed) {
    const full = path.join(root, file);
    const text = readFileSync(full, 'utf8');
    const next = rewrite(text, plan);
    if (next !== text) {
      writeFileSync(full, next);
      touched.push(file);
    }
  }
  console.log(`Renamed:\n${plan.map((r) => `  ${r.dir}/${r.file} -> ${r.renamed}`).join('\n')}`);
  console.log(`Rewrote the references in:\n  ${touched.join('\n  ') || '(none)'}`);
  console.log('Check the rewritten files: a reference this branch made to main\'s file of the same ID moved too.');
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [command, kind, title] = process.argv.slice(2);
  try {
    if (command === 'generate') generate();
    else if (command === 'check') check();
    else if (command === 'new' && (kind === 'adr' || kind === 'req')) create(kind, title);
    else if (command === 'renumber') renumber();
    else { console.error('Usage: docs.mjs generate | check | new adr|req "Title" | renumber'); process.exit(2); }
  } catch (error) {
    console.error(error.message);
    process.exit(1);
  }
}
