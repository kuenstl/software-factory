#!/usr/bin/env node
// Records the Jira responses the connector tests replay (tests/Factory.Tests/Connectors/Recorded/jira)
// from the local sandbox (tools/jira-sandbox/start-jira.sh). It builds project ACME with the issues,
// users and comments the tests name, makes each call the test makes and writes the answer. Only the
// base URL (-> https://jira.example.test) and the acceptance criteria field id (-> customfield_10200)
// are changed; users have example.test addresses. Run seed.mjs first (it creates the field).
// Deletes and recreates project ACME. Settings: JIRA_URL, JIRA_USER, JIRA_PASSWORD as in seed.mjs.
// Making a field required has no REST resource: with Playwright installed the script does it in the
// admin UI and undoes it afterwards; without, it stops and says what to click.
import { mkdirSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

let base = process.env.JIRA_URL ?? "http://localhost:2990/jira";
while (base.endsWith("/")) base = base.slice(0, -1);
const admin = { name: process.env.JIRA_USER ?? "admin", password: process.env.JIRA_PASSWORD ?? "admin" };
const out = join(dirname(fileURLToPath(import.meta.url)), "../../tests/Factory.Tests/Connectors/Recorded/jira");
const project = "ACME";
const fieldName = process.env.JIRA_FIELD_NAME ?? "Acceptance criteria";
const recordedField = "customfield_10200";
const page = 2; // JiraOptions.PageSize in JiraClientTests
const metaPage = 50; // the page size of the CheckProjectAsync tests

// Sandbox-only users; each one's password is its name.
const users = {
  bot: { name: "factory-bot", displayName: "Factory Bot" },
  fred: { name: "fred", displayName: "Fred F. User" },
  svc: { name: "svc-software-factory", displayName: "Software Factory" },
};
for (const u of Object.values(users)) u.password = u.name;

async function call(as, method, path, body, raw = false) {
  const response = await fetch(`${base}${path}`, {
    method,
    headers: {
      Authorization: "Basic " + Buffer.from(`${as.name}:${as.password}`).toString("base64"),
      "Content-Type": "application/json",
      Accept: "application/json",
    },
    body: body === undefined ? undefined : raw ? body : JSON.stringify(body),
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

let fieldId;
const recorded = [];
function record(file, result, status) {
  if (result.status !== status) throw new Error(`${file}: expected HTTP ${status}, got ${result.status} ${result.text.slice(0, 300)}`);
  const text = result.text
    .replaceAll(base, "https://jira.example.test")
    .replaceAll(fieldId, recordedField)
    .replaceAll(`"customId":${fieldId.replace("customfield_", "")}`, `"customId":${recordedField.replace("customfield_", "")}`);
  writeFileSync(join(out, file), text === "" ? "" : JSON.stringify(JSON.parse(text), null, 2) + "\n"); // some errors have no body
  recorded.push(`${file} (${status})`);
}

const q = (s) => encodeURIComponent(s);
const fields = () => `summary,description,status,issuetype,parent,${fieldId}`;
// The highest key so far, from the create answers: search may not show a new issue yet.
let lastKey = 0;
const counted = (key) => { lastKey = Math.max(lastKey, Number(key.split("-")[1])); return key; };
const create = async (as, f) => counted(expect(await call(as, "POST", "/rest/api/2/issue", { fields: { project: { key: project }, ...f } }), `create ${f.summary}`, 201).key);
const remove = async (key) => expect(await call(admin, "DELETE", `/rest/api/2/issue/${key}`), `delete ${key}`, 204);

// Fillers bring the key counter to the keys the tests use.
async function fillTo(nextKey) {
  const keys = [];
  for (let missing = nextKey - lastKey - 1; missing > 0; missing -= 50) {
    const updates = Array.from({ length: Math.min(50, missing) }, () => ({ fields: { project: { key: project }, summary: "filler", issuetype: { name: "Task" } } }));
    keys.push(...expect(await call(admin, "POST", "/rest/api/2/issue/bulk", { issueUpdates: updates }), "create fillers", 201).issues.map((i) => counted(i.key)));
  }
  if (lastKey + 1 !== nextKey) throw new Error(`the next key is ${project}-${lastKey + 1}, not ${project}-${nextKey}`);
  return keys;
}

async function transition(key, status) {
  const { transitions } = expect(await call(admin, "GET", `/rest/api/2/issue/${key}/transitions`), "read transitions", 200);
  const t = transitions.find((x) => x.to.name === status) ?? (() => { throw new Error(`${key} cannot go to ${status}`); })();
  expect(await call(admin, "POST", `/rest/api/2/issue/${key}/transitions`, { transition: { id: t.id } }), "transition", 204);
}

// Component/s required in the default field configuration, through the admin UI.
async function setComponentsRequired(required) {
  let playwright;
  try { playwright = createRequire(import.meta.url)("playwright"); } catch {
    throw new Error(`Playwright is not installed. In Jira: Administration > Issues > Field configurations > Default Field Configuration > Component/s > ${required ? "Required" : "Optional"}, then run again.`);
  }
  const browser = await playwright.chromium.launch();
  try {
    const p = await browser.newPage();
    await p.goto(`${base}/login.jsp`);
    await p.fill("#login-form-username", admin.name);
    await p.fill("#login-form-password", admin.password);
    await p.click("#login-form-submit");
    await p.waitForLoadState("networkidle");
    await p.goto(`${base}/secure/admin/ViewIssueFields.jspa`);
    if (await p.locator("#login-form-authenticatePassword").count()) { // administrator access (websudo)
      await p.fill("#login-form-authenticatePassword", admin.password);
      await p.click("#login-form-submit");
      await p.waitForLoadState("networkidle");
    }
    const link = p.locator("tr", { hasText: "Component/s" }).first().getByRole("link", { name: required ? "Required" : "Optional", exact: true });
    if (await link.count()) {
      await link.click();
      await p.waitForLoadState("networkidle");
    }
  } finally {
    await browser.close();
  }
}

mkdirSync(out, { recursive: true });

// Setup: users, issue types, the field, project ACME with a component.
for (const u of Object.values(users)) {
  // Application access through Jira Software: in the SDK's Jira, Jira Core has no group. A user without
  // access fails to sign in, and after a few failures Jira asks for a CAPTCHA that the REST API cannot pass.
  const r = await call(admin, "POST", "/rest/api/2/user", { name: u.name, password: u.password, displayName: u.displayName, emailAddress: `${u.name}@example.test`, applicationKeys: ["jira-software"] });
  expect(r, `create user ${u.name}`, 201, 400); // 400: exists
  expect(await call(admin, "POST", "/rest/api/2/group/user?groupname=jira-software-users", { name: u.name }), `access for ${u.name}`, 201, 400);
  expect(await call(u, "GET", "/rest/api/2/myself"), `sign in as ${u.name}`, 200);
}
const types = expect(await call(admin, "GET", "/rest/api/2/issuetype"), "list issue types", 200);
for (const name of ["Story", "Bug", "Epic"]) {
  if (!types.some((t) => t.name === name)) types.push(expect(await call(admin, "POST", "/rest/api/2/issuetype", { name, type: "standard" }), `create type ${name}`, 201));
}
const typeId = (name) => types.find((t) => t.name === name).id;
fieldId = expect(await call(admin, "GET", "/rest/api/2/field"), "list fields", 200).find((f) => f.custom && f.name === fieldName)?.id;
if (!fieldId) throw new Error(`no custom field "${fieldName}": run seed.mjs first`);

if ((await call(admin, "GET", `/rest/api/2/project/${project}`)).status === 200) {
  expect(await call(admin, "DELETE", `/rest/api/2/project/${project}`), "delete old project", 204);
}
expect(await call(admin, "POST", "/rest/api/2/project", {
  key: project, name: "Acme thermostat", projectTypeKey: "business", lead: admin.name,
  projectTemplateKey: "com.atlassian.jira-core-project-templates:jira-core-project-management",
}), "create project", 201);
let scheme;
for (const { id } of expect(await call(admin, "GET", "/rest/api/2/issuetypescheme"), "list schemes", 200).schemes) {
  if (expect(await call(admin, "GET", `/rest/api/2/issuetypescheme/${id}/associations`), "associations", 200).some((p) => p.key === project)) {
    scheme = expect(await call(admin, "GET", `/rest/api/2/issuetypescheme/${id}`), "read scheme", 200);
  }
}
const setTypes = async (...names) => expect(await call(admin, "PUT", `/rest/api/2/issuetypescheme/${scheme.id}`, {
  name: scheme.name, defaultIssueTypeId: typeId("Story"), issueTypeIds: names.map(typeId),
}), "set the project's issue types", 200);
const allTypes = ["Story", "Bug", "Epic", "Task", "Sub-task"];
await setTypes(...allTypes);
// The criteria field and Component/s on every screen of the project (400: there already).
for (const screen of expect(await call(admin, "GET", "/rest/api/2/screens"), "list screens", 200).filter((s) => s.name.startsWith(`${project}:`))) {
  const [tab] = expect(await call(admin, "GET", `/rest/api/2/screens/${screen.id}/tabs`), "tabs", 200);
  for (const id of [fieldId, "components"]) {
    expect(await call(admin, "POST", `/rest/api/2/screens/${screen.id}/tabs/${tab.id}/fields`, { fieldId: id }), "field on screen", 200, 400);
  }
}
expect(await call(admin, "POST", "/rest/api/2/component", { project, name: "Backend" }), "create component", 201);

// ACME-90, the epic.
let fillers = await fillTo(90);
await create(admin, { summary: "Save energy", issuetype: { name: "Epic" } });
record("issue-epic-ACME-90.json", await call(users.bot, "GET", "/rest/api/2/issue/ACME-90?fields=issuetype"), 200);

// ACME-101 to ACME-103, then nothing else in the project for the search.
fillers.push(...await fillTo(101));
const criteria = (lines, bullet) => lines.map((l, i) => `${bullet === "*" ? "*" : `${i + 1}.`} ${l}`).join("\n");
const acme101 = ["Between 22:00 and 06:00 the effective target is 3 °C below the set target", "Outside those hours the set target applies"];
await create(admin, { summary: "Night mode lowers the target temperature", description: "At night the thermostat should save energy by heating less.", issuetype: { name: "Story" }, [fieldId]: criteria(acme101, "*") });
await create(admin, { summary: "Reject target temperatures outside the safe range", issuetype: { name: "Story" } });
await create(admin, { summary: "Warn when the battery is low", description: "The display should warn when the battery is low.", issuetype: { name: "Story" } });
await transition("ACME-103", "In Progress");
for (const key of [...fillers, "ACME-90"]) await remove(key);

const search = (jql, startAt, f = fields(), size = page) => `/rest/api/2/search?jql=${q(jql)}&startAt=${startAt}&maxResults=${size}&fields=${f}`;
record("search-page1.json", await call(users.bot, "GET", search(`project = "${project}" ORDER BY key ASC`, 0)), 200);
record("search-page2.json", await call(users.bot, "GET", search(`project = "${project}" ORDER BY key ASC`, 2)), 200);
record("issue-type-ACME-101.json", await call(users.bot, "GET", "/rest/api/2/issue/ACME-101?fields=issuetype"), 200);

// ACME-101 read on its own: numbered criteria with a trailing line break, and Fred's comment.
expect(await call(admin, "PUT", "/rest/api/2/issue/ACME-101", { fields: { [fieldId]: criteria(acme101, "1.") + "\n" } }), "edit criteria", 204);
expect(await call(users.fred, "POST", "/rest/api/2/issue/ACME-101/comment", { body: "What happens exactly at 22:00?" }), "Fred's comment", 201);
record("issue-ACME-101.json", await call(users.bot, "GET", `/rest/api/2/issue/ACME-101?fields=${fields()}`), 200);
record("comments-ACME-101.json", await call(users.bot, "GET", `/rest/api/2/issue/ACME-101/comment?startAt=0&maxResults=${page}`), 200);
record("transitions-ACME-101.json", await call(users.bot, "GET", "/rest/api/2/issue/ACME-101/transitions"), 200);
record("comment-created.json", await call(users.svc, "POST", "/rest/api/2/issue/ACME-101/comment", { body: "Spec approved" }), 201);

// A sub-task in a project whose issue types leave out the sub-task type: Jira refuses it.
const subTask = { parent: { key: "ACME-101" }, summary: "Add the setback constant", description: "" };
await setTypes(...allTypes.filter((t) => t !== "Sub-task"));
try {
  record("error-400.json", await call(users.bot, "POST", "/rest/api/2/issue", { fields: { project: { key: project }, ...subTask, issuetype: { name: "Sub-task" } } }), 400);
} finally {
  await setTypes(...allTypes);
}

// ACME-105, the sub-task.
fillers = await fillTo(105);
const created = await call(users.bot, "POST", "/rest/api/2/issue", { fields: { project: { key: project }, ...subTask, issuetype: { name: "Sub-task" } } });
record("issue-created.json", created, 201);
counted(created.json.key);
for (const key of fillers) await remove(key);
record("issue-ACME-105.json", await call(users.bot, "GET", `/rest/api/2/issue/ACME-105?fields=${fields()}`), 200);
record("comments-empty.json", await call(users.bot, "GET", `/rest/api/2/issue/ACME-105/comment?startAt=0&maxResults=${page}`), 200);

// Errors.
record("error-404.json", await call(users.bot, "GET", `/rest/api/2/issue/ACME-999?fields=${fields()}`), 404);
record("error-400-createmeta.json", await call(users.bot, "GET", `/rest/api/2/issue/createmeta/NOPE/issuetypes?startAt=0&maxResults=${metaPage}`), 400);
// Jira's field names ignore case (statuscategory works); a German field name does not exist.
record("error-400-jql.json", await call(users.bot, "GET", `/rest/api/2/search?jql=${q(`project = "${project}" AND (statusKategorie != Done)`)}&maxResults=0&fields=summary`), 400);

// The project's create metadata, while Component/s is required.
await setComponentsRequired(true);
try {
  const meta = `/rest/api/2/issue/createmeta/${project}/issuetypes`;
  record("createmeta-issuetypes.json", await call(users.bot, "GET", `${meta}?startAt=0&maxResults=${metaPage}`), 200);
  record("createmeta-story.json", await call(users.bot, "GET", `${meta}/${typeId("Story")}?startAt=0&maxResults=${metaPage}`), 200);
  record("createmeta-subtask.json", await call(users.bot, "GET", `${meta}/${typeId("Sub-task")}?startAt=0&maxResults=${metaPage}`), 200);
} finally {
  await setComponentsRequired(false);
}

// A user who reads Jira in German, with only ACME-101 and its sub-task left.
await remove("ACME-102");
await remove("ACME-103");
expect(await call(users.fred, "PUT", "/rest/api/2/mypreferences?key=jira.user.locale", "de_DE", true), "German for Fred", 204);
try {
  record("search-translated-subtask.json", await call(users.fred, "GET", search(`project = "${project}" ORDER BY key ASC`, 0, "summary,description,status,issuetype,parent")), 200);
} finally {
  expect(await call(users.fred, "DELETE", "/rest/api/2/mypreferences?key=jira.user.locale"), "Fred back to the default language", 204);
}

record("myself.json", await call(users.bot, "GET", "/rest/api/2/myself"), 200);

const server = expect(await call(admin, "GET", "/rest/api/2/serverInfo"), "server info", 200);
console.log(`Recorded from Jira ${server.version} (${fieldId} -> ${recordedField}) into ${out}:\n  ${recorded.join("\n  ")}`);
