#!/usr/bin/env node
// Records the Bitbucket responses the connector tests replay (tests/Factory.Tests/Connectors/Recorded/bitbucket)
// from the local sandbox (tools/bitbucket-sandbox/start-bitbucket.sh). It builds repository ACME/thermostat
// from samples/demo-repo with the branches, pull requests and comments the tests name, makes each call
// the test makes, with a personal HTTP access token as the factory would, and writes the answer. Only the
// base URL (-> https://bitbucket.example.test) is changed; the user has an example.test address.
// Deletes and recreates the repository. Settings: BITBUCKET_URL, BITBUCKET_USER, BITBUCKET_PASSWORD.
import { execFileSync } from "node:child_process";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

// Child processes find git and tar only in fixed system directories, never in one the user can write.
const PATH = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
const run = (command, args, options = {}) => execFileSync(command, args, { ...options, env: { ...(options.env ?? process.env), PATH } });

let base = process.env.BITBUCKET_URL ?? "http://localhost:7990/bitbucket";
while (base.endsWith("/")) base = base.slice(0, -1);
const host = new URL(base).hostname;
const admin = { basic: Buffer.from(`${process.env.BITBUCKET_USER ?? "admin"}:${process.env.BITBUCKET_PASSWORD ?? "admin"}`).toString("base64") };
const root = join(dirname(fileURLToPath(import.meta.url)), "../..");
const out = join(root, "tests/Factory.Tests/Connectors/Recorded/bitbucket");
const project = "ACME";
const slug = "thermostat";
const api = `/rest/api/latest/projects/${project}/repos/${slug}`;
const page = 2; // BitbucketOptions.PageSize in BitbucketClientTests
const file = "src/Acme.Thermostat/Thermostat.cs";
// The factory's service account, a sandbox-only user; its password is its name.
const svc = { name: "svc-software-factory", displayName: "Software Factory" };

async function call(as, method, path, body, accept = "application/json") {
  const response = await fetch(`${base}${path}`, {
    method,
    headers: {
      Authorization: as.token ? `Bearer ${as.token}` : `Basic ${as.basic}`,
      "Content-Type": "application/json",
      Accept: accept,
      "X-Atlassian-Token": "no-check",
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
  return { status: response.status, json, text, type: response.headers.get("content-type") ?? "", retryAfter: response.headers.get("retry-after") };
}

function expect(result, what, ...ok) {
  if (!ok.includes(result.status)) throw new Error(`${what}: HTTP ${result.status} ${result.text.slice(0, 300)}`);
  return result.json;
}

const recorded = [];
function record(name, result, status) {
  if (result.status !== status) throw new Error(`${name}: expected HTTP ${status}, got ${result.status} ${result.text.slice(0, 300)}`);
  const text = result.text
    .replaceAll(base, "https://bitbucket.example.test")
    .replaceAll(`ssh://git@${host}:7999`, "ssh://git@bitbucket.example.test:7999");
  writeFileSync(join(out, name), name.endsWith(".json") ? JSON.stringify(JSON.parse(text), null, 2) + "\n" : text);
  recorded.push(`${name} (${status}, ${result.type.split(";")[0] || "no body"})`);
}

// git with fixed names and times, so that commit ids stay the same from one recording to the next.
const work = mkdtempSync(join(tmpdir(), "bitbucket-record-"));
let tick = 0;
function git(...args) {
  tick += 60;
  const date = `${1797120000 + tick} +0000`; // 2026-12-13
  return run("git", ["-c", "core.hooksPath=/dev/null", ...args], {
    cwd: work,
    encoding: "utf8",
    env: { ...process.env, GIT_AUTHOR_NAME: svc.displayName, GIT_AUTHOR_EMAIL: `${svc.name}@example.test`, GIT_COMMITTER_NAME: svc.displayName, GIT_COMMITTER_EMAIL: `${svc.name}@example.test`, GIT_AUTHOR_DATE: date, GIT_COMMITTER_DATE: date, GIT_TERMINAL_PROMPT: "0" },
  }).trim();
}
function edit(path, from, to) {
  const full = join(work, path);
  const text = readFileSync(full, "utf8");
  if (!text.includes(from)) throw new Error(`${path} has no "${from.trim()}"`);
  writeFileSync(full, text.replace(from, to));
}
function branch(name, from, change, message) {
  git("checkout", "-q", "-B", name, from);
  change();
  git("commit", "-q", "-a", "-m", message);
}
const push = (...refs) => git("-c", `http.extraHeader=Authorization: Bearer ${svc.token}`, "push", "-q", "--force", `${base}/scm/${project.toLowerCase()}/${slug}.git`, ...refs.map((r) => `refs/heads/${r}:refs/heads/${r}`));
const pullRequest = (from, title, description) => ({
  title, description,
  fromRef: { id: `refs/heads/${from}`, repository: { slug, project: { key: project } } },
  toRef: { id: "refs/heads/main", repository: { slug, project: { key: project } } },
});

mkdirSync(out, { recursive: true });
try {
  // The service account with write access to project ACME and a personal HTTP access token.
  expect(await call(admin, "POST", `/rest/api/latest/admin/users?name=${svc.name}&password=${svc.name}&displayName=${encodeURIComponent(svc.displayName)}&emailAddress=${svc.name}%40example.test&addToDefaultGroup=true&notify=false`), `create ${svc.name}`, 204, 409);
  if ((await call(admin, "GET", `/rest/api/latest/projects/${project}`)).status === 404) {
    expect(await call(admin, "POST", "/rest/api/latest/projects", { key: project, name: "Acme" }), "create project", 201);
  }
  expect(await call(admin, "PUT", `/rest/api/latest/projects/${project}/permissions/users?name=${svc.name}&permission=PROJECT_WRITE`), "project access", 204);
  svc.token = expect(await call({ basic: Buffer.from(`${svc.name}:${svc.name}`).toString("base64") }, "PUT", `/rest/access-tokens/latest/users/${svc.name}`,
    { name: `record-${Date.now()}`, permissions: ["PROJECT_READ", "REPO_WRITE"], expiryDays: 1 }), "create token", 200).token;

  // A fresh repository (the delete is asynchronous: 202, then the slug is free once GET answers 404).
  if (expect(await call(admin, "DELETE", api), "delete old repository", 202, 204) !== undefined) {
    for (let i = 0; i < 60 && (await call(admin, "GET", api)).status !== 404; i++) await new Promise((r) => setTimeout(r, 1000));
  }
  expect(await call(admin, "POST", `/rest/api/latest/projects/${project}/repos`, { name: "Thermostat", scmId: "git", defaultBranch: "main" }), "create repository", 201);

  // main: the demo repository as committed; Release; and the factory's first branch for ACME-101.
  git("init", "-q", "-b", "main");
  // The demo repository as committed, without a shell: git archive into tar.
  run("tar", ["-x", "-C", work], { input: run("git", ["-C", root, "archive", "HEAD:samples/demo-repo"], { maxBuffer: 64 * 1024 * 1024 }) });
  git("add", "-A");
  git("commit", "-q", "-m", "Acme thermostat");
  git("branch", "Release");
  branch("factory/ACME-101-1", "main", () => edit(file, "    public const double Hysteresis = 0.5;\n",
    "    public const double Hysteresis = 0.5;\n\n    /// <summary>How much night mode lowers the target (ACME-101).</summary>\n    public const double NightSetback = 3.0;\n"), "ACME-101 night mode");
  push("main", "Release", "factory/ACME-101-1");

  record("branches-page1.json", await call(svc, "GET", `${api}/branches?orderBy=ALPHABETICAL&start=0&limit=${page}`), 200);
  record("branches-page2.json", await call(svc, "GET", `${api}/branches?orderBy=ALPHABETICAL&start=${page}&limit=${page}`), 200);

  // Pull requests 1 to 6 are made and deleted, so that the tests' 7, 8 and 9 come next.
  branch("filler", "main", () => edit("README.md", "#", "# "), "filler");
  branch("factory/ACME-102-2", "main", () => edit(file, "public sealed class Thermostat\n", "public sealed class Thermostat // ACME-102\n"), "ACME-102 safe range");
  push("filler", "factory/ACME-102-2");
  for (let id = 1; id <= 6; id++) {
    const created = expect(await call(svc, "POST", `${api}/pull-requests`, pullRequest("filler", "filler", "")), "filler pull request", 201);
    if (created.id !== id) throw new Error(`pull request ${created.id} instead of ${id}: the repository is not new`);
    expect(await call(admin, "DELETE", `${api}/pull-requests/${id}`, { version: created.version }), "delete filler", 204);
  }
  expect(await call(svc, "POST", `${api}/pull-requests`, pullRequest("factory/ACME-101-1", "ACME-101", "Run report of ACME-101")), "pull request 7", 201);
  expect(await call(svc, "POST", `${api}/pull-requests`, pullRequest("factory/ACME-102-2", "ACME-102", "Run report of ACME-102")), "pull request 8", 201);

  record("pull-requests.json", await call(svc, "GET", `${api}/pull-requests?state=OPEN&order=NEWEST&start=0&limit=${page}`), 200);
  record("pull-request-7.json", await call(svc, "GET", `${api}/pull-requests/7`), 200);
  record("pull-request-7.diff", await call(svc, "GET", `${api}/pull-requests/7.diff`, undefined, "text/plain"), 200);
  record("error-404.json", await call(svc, "GET", `${api}/pull-requests/99`), 404);
  const missingDiff = await call(svc, "GET", `${api}/pull-requests/99.diff`, undefined, "text/plain");
  if (missingDiff.status !== 404) throw new Error(`99.diff: HTTP ${missingDiff.status}`);
  recorded.push(`(not written) pull-requests/99.diff (404, ${missingDiff.type.split(";")[0] || "no body"})`);
  record("error-409.json", await call(svc, "POST", `${api}/pull-requests`, pullRequest("factory/ACME-101-1", "ACME-101 again", "")), 409);

  // Comments on pull request 7: an added line, a context line next to the change, and one without anchor.
  record("comment-created.json", await call(svc, "POST", `${api}/pull-requests/7/comments`,
    { text: "Major: night window is not tested at 06:00", anchor: { path: file, line: 10, lineType: "ADDED", fileType: "TO" } }), 201);
  record("comment-context-created.json", await call(svc, "POST", `${api}/pull-requests/7/comments`,
    { text: "Minor: unchanged guard", anchor: { path: file, line: 8, lineType: "CONTEXT", fileType: "TO" } }), 201);
  record("comment-general-created.json", await call(svc, "POST", `${api}/pull-requests/7/comments`, { text: "General remark" }), 201);

  // Pull request 9, the one the factory creates.
  branch("factory/ACME-101-3", "factory/ACME-101-1", () => edit(file, "    public const double NightSetback = 3.0;\n", "    public const double NightSetback = 3.0; // ACME-101 run 3\n"), "ACME-101 night mode, run 3");
  push("factory/ACME-101-3");
  record("pull-request-created.json", await call(svc, "POST", `${api}/pull-requests`, pullRequest("factory/ACME-101-3", "ACME-101 night mode", "Run report of ACME-101 night mode")), 201);

  // The description limit (UNVERIFIED in docs/api-notes/bitbucket.md): what Bitbucket says to 32768 and 32769 characters.
  for (const length of [32768, 32769]) {
    const tried = await call(svc, "POST", `${api}/pull-requests`, pullRequest("filler", `description of ${length}`, "d".repeat(length)));
    recorded.push(`(not written) a description of ${length} characters: HTTP ${tried.status} ${tried.text.slice(0, 200)}`);
    if (tried.status === 201) expect(await call(admin, "DELETE", `${api}/pull-requests/${tried.json.id}`, { version: tried.json.version }), "delete the try", 204);
  }

  record("repository.json", await call(svc, "GET", api), 200);
  record("error-404-repository.json", await call(svc, "GET", `/rest/api/latest/projects/${project}/repos/nope`), 404);

  const about = expect(await call(admin, "GET", "/rest/api/latest/application-properties"), "version", 200);
  console.log(`Recorded from Bitbucket ${about.version} into ${out}:\n  ${recorded.join("\n  ")}`);
} finally {
  rmSync(work, { recursive: true, force: true });
}
