#!/usr/bin/env node
// Seeds a local Bitbucket (tools/bitbucket-sandbox/start-bitbucket.sh) for the factory: a project, a
// repository holding samples/demo-repo on branch main, and a repository HTTP access token, the factory's
// bearer token for REST and git. Safe to run twice: an existing repository is kept and not pushed again.
// Settings by environment: BITBUCKET_URL (default http://localhost:7990/bitbucket), BITBUCKET_USER and
// BITBUCKET_PASSWORD (default admin/admin), BITBUCKET_PROJECT_KEY (default SBX), BITBUCKET_REPO (default thermostat).
import { execFileSync } from "node:child_process";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

// Child processes find git and tar only in fixed system directories, never in one the user can write.
const PATH = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
const run = (command, args, options = {}) => execFileSync(command, args, { ...options, env: { ...(options.env ?? process.env), PATH } });

let base = process.env.BITBUCKET_URL ?? "http://localhost:7990/bitbucket";
while (base.endsWith("/")) base = base.slice(0, -1);
const auth = "Basic " + Buffer.from(`${process.env.BITBUCKET_USER ?? "admin"}:${process.env.BITBUCKET_PASSWORD ?? "admin"}`).toString("base64");
const projectKey = process.env.BITBUCKET_PROJECT_KEY ?? "SBX";
const slug = process.env.BITBUCKET_REPO ?? "thermostat";
const root = join(dirname(fileURLToPath(import.meta.url)), "../..");

async function call(method, path, body) {
  const response = await fetch(`${base}${path}`, {
    method,
    headers: { Authorization: auth, "Content-Type": "application/json", Accept: "application/json", "X-Atlassian-Token": "no-check" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
  return { status: response.status, json, text };
}

function expect(result, what, ...ok) {
  if (!ok.includes(result.status)) throw new Error(`${what}: HTTP ${result.status} ${result.text.slice(0, 300)}`);
  return result.json;
}

const me = expect(await call("GET", "/rest/api/latest/application-properties"), "sign in", 200);
console.log(`Bitbucket ${me.version}`);

// 1. Project.
if ((await call("GET", `/rest/api/latest/projects/${projectKey}`)).status === 404) {
  expect(await call("POST", "/rest/api/latest/projects", { key: projectKey, name: "Factory sandbox" }), "create project", 201);
}
console.log(`project ${projectKey}`);

// 2. Repository and a repository access token: the factory reads, opens pull requests, comments and
// pushes branches with it.
const repo = `/rest/api/latest/projects/${projectKey}/repos/${slug}`;
const fresh = (await call("GET", repo)).status === 404;
if (fresh) {
  expect(await call("POST", `/rest/api/latest/projects/${projectKey}/repos`, { name: slug, scmId: "git", defaultBranch: "main" }), "create repository", 201);
}
const created = expect(await call("PUT", `/rest/access-tokens/latest/projects/${projectKey}/repos/${slug}`,
  { name: `factory-${Date.now()}`, permissions: ["REPO_WRITE"], expiryDays: 90 }), "create access token", 200);
console.log(`repository ${projectKey}/${slug}`);

// 3. The demo repository on main, pushed with the new token as the factory pushes (Bearer header).
if (fresh) {
  const work = mkdtempSync(join(tmpdir(), "bitbucket-seed-"));
  try {
    const git = (...args) => run("git", ["-c", "core.hooksPath=/dev/null", "-C", work, ...args], { encoding: "utf8", env: { ...process.env, GIT_AUTHOR_NAME: "Sandbox", GIT_AUTHOR_EMAIL: "sandbox@example.test", GIT_COMMITTER_NAME: "Sandbox", GIT_COMMITTER_EMAIL: "sandbox@example.test", GIT_TERMINAL_PROMPT: "0" } });
    git("init", "-q", "-b", "main");
    // The demo repository as committed, without a shell: git archive into tar.
    run("tar", ["-x", "-C", work], { input: run("git", ["-C", root, "archive", "HEAD:samples/demo-repo"], { maxBuffer: 64 * 1024 * 1024 }) });
    git("add", "-A");
    git("commit", "-q", "-m", "Acme thermostat");
    git("-c", `http.extraHeader=Authorization: Bearer ${created.token}`, "push", "-q", `${base}/scm/${projectKey.toLowerCase()}/${slug}.git`, "main");
    console.log("pushed samples/demo-repo to main");
  } finally {
    rmSync(work, { recursive: true, force: true });
  }
}

console.log(`
Done. Point the factory at it (https needs the proxy, docs/bitbucket-sandbox.md):
  Factory:SourceControl=Bitbucket
  Factory:Bitbucket:BaseUrl=https://localhost:7991/bitbucket
  Factory:Repository:Owner=${projectKey}
  Factory:Repository:Name=${slug}
Repository access token (shown once, store it with: dotnet run --project src/Factory.Web -- secrets set bitbucket-token <last valid day>):
  ${created.token}
`);
