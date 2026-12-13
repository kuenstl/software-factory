#!/usr/bin/env node
// Records the TeamCity responses the connector tests replay (tests/Factory.Tests/Connectors/Recorded/teamcity)
// from the local sandbox (tools/teamcity-sandbox/start-teamcity.sh, set up in the browser once). It creates
// project SoftwareFactory with build configuration SoftwareFactory_AiRun ("AI run") over a local git
// repository made from samples/demo-repo, authorizes the sandbox agent, queues, runs, cancels and pauses
// builds as the tests do, with an access token as the factory would, and writes the answers. Only the base
// URL (-> https://teamcity.example.test) is changed. Settings: TEAMCITY_URL, TEAMCITY_USER, TEAMCITY_PASSWORD
// (the administrator made in the first-start wizard; default admin/admin).
import { execFileSync, spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { existsSync, mkdirSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

// Child processes find git and tar only in fixed system directories, never in one the user can write.
const PATH = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
const run = (command, args, options = {}) => execFileSync(command, args, { ...options, env: { ...(options.env ?? process.env), PATH } });

let base = process.env.TEAMCITY_URL ?? "http://localhost:8111";
while (base.endsWith("/")) base = base.slice(0, -1);
const here = dirname(fileURLToPath(import.meta.url));
const root = join(here, "../..");
const out = join(root, "tests/Factory.Tests/Connectors/Recorded/teamcity");
const admin = { basic: Buffer.from(`${process.env.TEAMCITY_USER ?? "admin"}:${process.env.TEAMCITY_PASSWORD ?? "admin"}`).toString("base64") };
// A new random password each run, set below also on a user an earlier run created.
const svc = { name: "svc-software-factory", password: randomUUID() };
const projectId = "SoftwareFactory";
const buildType = "SoftwareFactory_AiRun";
const branch = "factory/ACME-101-1";
const work = join(here, "work/record");
const gate = join(work, "go"); // the build step waits for this file, so that a running build can be recorded

async function call(as, method, path, body, { accept = "application/json", type = "application/json" } = {}) {
  const response = await fetch(`${base}${path}`, {
    method,
    headers: { Authorization: as.token ? `Bearer ${as.token}` : `Basic ${as.basic}`, "Content-Type": type, Accept: accept, Origin: base },
    body: body === undefined ? undefined : typeof body === "string" ? body : JSON.stringify(body),
  });
  const text = await response.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
  return { status: response.status, json, text, type: response.headers.get("content-type") ?? "" };
}

function expect(result, what, ...ok) {
  if (!ok.includes(result.status)) throw new Error(`${what}: HTTP ${result.status} ${result.text.slice(0, 300)}`);
  return result.json ?? result.text;
}

const recorded = [];
function record(name, result, status) {
  if (result.status !== status) throw new Error(`${name}: expected HTTP ${status}, got ${result.status} ${result.text.slice(0, 300)}`);
  writeFileSync(join(out, name), JSON.stringify(JSON.parse(result.text.replaceAll(base, "https://teamcity.example.test")), null, 2) + "\n");
  recorded.push(`${name} (${status})`);
}
const note = (what, result) => recorded.push(`(not written) ${what}: HTTP ${result.status} ${result.type.split(";")[0] || "no body"} ${result.text.slice(0, 160).replace(/\s+/g, " ")}`);

async function until(what, check, seconds = 300) {
  for (let i = 0; i < seconds; i++) {
    const value = await check();
    if (value) return value;
    await new Promise((r) => setTimeout(r, 1000));
  }
  throw new Error(`timed out waiting for ${what}`);
}
const build = (id) => call(svc, "GET", `/app/rest/builds/id:${id}`);
const state = async (id) => (await build(id)).json?.state;

mkdirSync(out, { recursive: true });
rmSync(work, { recursive: true, force: true });
mkdirSync(work, { recursive: true });

// A local repository with main and the factory's branch; TeamCity reads it over file://.
const git = (...args) => run("git", ["-c", "core.hooksPath=/dev/null", "-C", join(work, "src"), ...args], { encoding: "utf8", env: { ...process.env, GIT_AUTHOR_NAME: "Sandbox", GIT_AUTHOR_EMAIL: "sandbox@example.test", GIT_COMMITTER_NAME: "Sandbox", GIT_COMMITTER_EMAIL: "sandbox@example.test" } });
mkdirSync(join(work, "src"));
git("init", "-q", "-b", "main");
// The demo repository as committed, without a shell: git archive into tar.
run("tar", ["-x", "-C", join(work, "src")], { input: run("git", ["-C", root, "archive", "HEAD:samples/demo-repo"], { maxBuffer: 64 * 1024 * 1024 }) });
git("add", "-A");
git("commit", "-q", "-m", "Acme thermostat");
git("branch", branch);
run("git", ["clone", "-q", "--bare", join(work, "src"), join(work, "repo.git")]);
// TeamCity refuses file:// URLs ("Local file URLs are forbidden for security reasons", 2026.2.3), so git
// daemon serves the repository read-only on the loopback interface while the script runs.
// git found in the fixed directories, by its absolute path.
const gitBinary = PATH.split(":").map((dir) => join(dir, "git")).find((file) => existsSync(file)) ?? "/usr/bin/git";
const daemon = spawn(gitBinary, ["daemon", "--reuseaddr", "--export-all", `--base-path=${work}`, "--listen=127.0.0.1", "--port=9419", work], { env: { PATH, HOME: process.env.HOME }, stdio: "ignore" });
process.on("exit", () => daemon.kill());
await until("git daemon", async () => { try { run("git", ["ls-remote", "git://127.0.0.1:9419/repo.git"], { stdio: "ignore" }); return true; } catch { return false; } }, 30);

// The factory's user (it queues, cancels and reads builds), with its own token. The token call (POST, the token in
// "value") worked on 2026.2.3 though the docs do not show it. UNVERIFIED: the role id PROJECT_ADMIN with scope
// p:<project>, since that server refused role assignments (per-project permissions off).
expect(await call(admin, "POST", "/app/rest/users", { username: svc.name, password: svc.password, name: "Software Factory", email: `${svc.name}@example.test` }), `create ${svc.name}`, 200, 400, 409, 500);
// PUT .../password with the password as text/plain: 204 on 2026.2.3.
expect(await call(admin, "PUT", `/app/rest/users/username:${svc.name}/password`, svc.password, { type: "text/plain" }), "set the password", 204, 200);
if ((await call(admin, "GET", `/app/rest/projects/id:${projectId}`)).status === 200) {
  expect(await call(admin, "DELETE", `/app/rest/projects/id:${projectId}`), "delete old project", 204, 200);
}
expect(await call(admin, "POST", "/app/rest/projects", { parentProject: { locator: "id:_Root" }, name: "Software Factory", id: projectId }), "create project", 200);
// A new TeamCity has per-project permissions off: then it refuses role assignments (400), and every user
// may queue, cancel and read builds, so the role is only needed where they are on.
const role = await call(admin, "PUT", `/app/rest/users/username:${svc.name}/roles/PROJECT_ADMIN/p:${projectId}`);
if (!(role.status === 200 || (role.status === 400 && role.text.includes("per-project permissions are disabled")))) expect(role, "project role", 200);
const self = { basic: Buffer.from(`${svc.name}:${svc.password}`).toString("base64") };
await call(self, "DELETE", `/app/rest/users/username:${svc.name}/tokens/record`);
svc.token = expect(await call(self, "POST", `/app/rest/users/username:${svc.name}/tokens/record`), "create token", 200).value;

// VCS root, build configuration, one command line step, artifact rules.
// Not shown in the docs, but they worked on 2026.2.3: the property teamcity:branchSpec, the POST to …/steps and the
// PUT to …/settings/artifactRules.
expect(await call(admin, "POST", "/app/rest/vcs-roots", {
  id: `${projectId}_Repo`, name: "thermostat", vcsName: "jetbrains.git", project: { id: projectId },
  properties: { property: [
    { name: "url", value: "git://127.0.0.1:9419/repo.git" },
    { name: "branch", value: "refs/heads/main" },
    { name: "teamcity:branchSpec", value: "+:refs/heads/*" },
    { name: "authMethod", value: "ANONYMOUS" },
  ] },
}), "create VCS root", 200);
expect(await call(admin, "POST", `/app/rest/projects/id:${projectId}/buildTypes`, { id: buildType, name: "AI run" }), "create build configuration", 200);
expect(await call(admin, "POST", `/app/rest/buildTypes/id:${buildType}/vcs-root-entries`, { id: `${projectId}_Repo`, "vcs-root": { id: `${projectId}_Repo` } }), "attach VCS root", 200);
// The step waits for the gate file, writes a patch and a run report like factory-ai-run.sh, and reports
// nine passed tests with service messages, as the product's test run would.
const script = [
  `while [ ! -f "${gate}" ]; do sleep 1; done`,
  "mkdir -p out/reports",
  "printf 'diff --git a/src/Acme.Thermostat/Thermostat.cs b/src/Acme.Thermostat/Thermostat.cs\\n' > out/patch.diff",
  `printf '{"status":"succeeded","summary":"Night mode lowers the target"}\\n' > out/reports/run-report.json`,
  "for i in 1 2 3 4 5 6 7 8 9; do echo \"##teamcity[testStarted name='night.mode.$i']\"; echo \"##teamcity[testFinished name='night.mode.$i']\"; done",
].join("\n");
expect(await call(admin, "POST", `/app/rest/buildTypes/id:${buildType}/steps`, {
  name: "AI run", type: "simpleRunner",
  properties: { property: [{ name: "script.content", value: script }, { name: "use.custom.script", value: "true" }] },
}), "add step", 200);
expect(await call(admin, "PUT", `/app/rest/buildTypes/id:${buildType}/settings/artifactRules`, "out => .", { type: "text/plain", accept: "text/plain" }), "artifact rules", 200);

// The sandbox agent, authorized and enabled.
const agent = await until("the sandbox agent to connect", async () =>
  (await call(admin, "GET", "/app/rest/agents?locator=authorized:any,connected:true")).json?.agent?.[0]);
expect(await call(admin, "PUT", `/app/rest/agents/id:${agent.id}/authorized`, "true", { type: "text/plain", accept: "text/plain" }), "authorize agent", 200);
const enable = async (on) => expect(await call(admin, "PUT", `/app/rest/agents/id:${agent.id}/enabled`, String(on), { type: "text/plain", accept: "text/plain" }), "enable agent", 200);

const queue = (properties) => call(svc, "POST", "/app/rest/buildQueue", { buildType: { id: buildType }, branchName: branch, properties: { property: properties } });

// A queued build: the agent is disabled, so it stays in the queue; then it is cancelled through the queue.
await enable(false);
const queued = await queue([{ name: "factory.bundleUrl", value: "https://factory.example.test/b/once" }]);
record("build-queued.json", queued, 200);
const queuedId = queued.json.id;
note(`builds/id:${queuedId} while queued`, await build(queuedId));
record("build-queued-read.json", await call(svc, "GET", `/app/rest/buildQueue/id:${queuedId}`), 200);
record("build-queued-cancelled.json", await call(svc, "POST", `/app/rest/buildQueue/id:${queuedId}`, { comment: "run stopped", readdIntoQueue: false }), 200);
note(`buildQueue/id:${queuedId} after the cancel`, await call(svc, "GET", `/app/rest/buildQueue/id:${queuedId}`));

// A password parameter: what the queue answers (the value must not come back).
const withPassword = await queue([{ name: "env.COPILOT_GITHUB_TOKEN", value: "t0k-sandbox", type: { rawValue: "password" } }]);
expect(withPassword, "queue with a password", 200);
// Only whether the value came back is logged, never the answer itself.
const echoed = withPassword.text.includes("t0k-sandbox");
recorded.push(`(not written) queue with a password parameter: the value ${echoed ? "comes back in the answer" : "does not come back"}`);
const withPasswordId = Number(withPassword.json.id);
expect(await call(svc, "POST", `/app/rest/buildQueue/id:${withPasswordId}`, { comment: "not needed", readdIntoQueue: false }), "cancel", 200);

// An unknown build configuration (404 on 2026.2.3, docs/api-notes/teamcity.md).
note("queue an unknown build configuration", await call(svc, "POST", "/app/rest/buildQueue", { buildType: { id: "Missing" }, branchName: branch, properties: { property: [] } }));

// A build that runs, then finishes with its artifacts.
await enable(true);
const ran = expect(await queue([{ name: "factory.bundleUrl", value: "https://factory.example.test/b/once" }]), "queue", 200).id;
await until("the build to start", async () => (await state(ran)) === "running");
record("build-running.json", await build(ran), 200);
writeFileSync(gate, "");
await until("the build to finish", async () => (await state(ran)) === "finished");
await until("the build's artifacts", async () => (await call(svc, "GET", `/app/rest/builds/id:${ran}/artifacts/children/`)).json?.count > 0, 60);
record("build-finished.json", await build(ran), 200);
record("artifacts-root.json", await call(svc, "GET", `/app/rest/builds/id:${ran}/artifacts/children/`), 200);
record("artifacts-reports.json", await call(svc, "GET", `/app/rest/builds/id:${ran}/artifacts/children/reports`), 200);
const content = await call(svc, "GET", `/app/rest/builds/id:${ran}/artifacts/content/reports/run-report.json`, undefined, { accept: "*/*" });
writeFileSync(join(out, "run-report.json"), content.text);
recorded.push(`run-report.json (${content.status}, ${content.type.split(";")[0]})`);
note(`artifacts/content/missing.txt of ${ran}`, await call(svc, "GET", `/app/rest/builds/id:${ran}/artifacts/content/missing.txt`, undefined, { accept: "*/*" }));
note("builds/id:999999", await build(999999));
note("buildQueue/id:999999", await call(svc, "GET", "/app/rest/buildQueue/id:999999"));

// The build configuration, paused and not.
record("build-type.json", await call(svc, "GET", `/app/rest/buildTypes/id:${buildType}?fields=id,name,paused`), 200);
expect(await call(admin, "PUT", `/app/rest/buildTypes/id:${buildType}/paused`, "true", { type: "text/plain", accept: "text/plain" }), "pause", 200);
record("build-type-paused.json", await call(svc, "GET", `/app/rest/buildTypes/id:${buildType}?fields=id,name,paused`), 200);
expect(await call(admin, "PUT", `/app/rest/buildTypes/id:${buildType}/paused`, "false", { type: "text/plain", accept: "text/plain" }), "unpause", 200);
note("buildTypes/id:Missing", await call(svc, "GET", "/app/rest/buildTypes/id:Missing?fields=id,name,paused"));

const server = expect(await call(admin, "GET", "/app/rest/server"), "server", 200);
console.log(`Recorded from TeamCity ${server.version} into ${out} (builds ${queuedId} queued, ${ran} finished):\n  ${recorded.join("\n  ")}`);
daemon.kill(); // else the running child keeps Node from exiting
if (existsSync(work)) rmSync(work, { recursive: true, force: true });
