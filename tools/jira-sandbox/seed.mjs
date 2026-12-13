#!/usr/bin/env node
// Seeds a local Jira (tools/jira-sandbox/start-jira.sh) for the factory: an issue type, a custom
// field for acceptance criteria on the default screen, a project and a personal access token.
// Safe to run twice. Settings by environment: JIRA_URL (default http://localhost:2990/jira),
// JIRA_USER and JIRA_PASSWORD (default admin/admin), JIRA_PROJECT_KEY (default SBX),
// JIRA_ISSUE_TYPE (default "Feature Request"), JIRA_FIELD_NAME (default "Acceptance criteria").
// The workflow and the "required" setting of the field have no REST resource: docs/jira-sandbox.md.
const base = (process.env.JIRA_URL ?? "http://localhost:2990/jira").replace(/\/+$/, "");
const user = process.env.JIRA_USER ?? "admin";
const password = process.env.JIRA_PASSWORD ?? "admin";
const projectKey = process.env.JIRA_PROJECT_KEY ?? "SBX";
const issueTypeName = process.env.JIRA_ISSUE_TYPE ?? "Feature Request";
const fieldName = process.env.JIRA_FIELD_NAME ?? "Acceptance criteria";
const auth = "Basic " + Buffer.from(`${user}:${password}`).toString("base64");

async function call(method, path, body) {
  const response = await fetch(`${base}${path}`, {
    method,
    headers: { Authorization: auth, "Content-Type": "application/json", Accept: "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
  return { status: response.status, json, text };
}

function expect(result, what, ...ok) {
  if (!ok.includes(result.status)) {
    throw new Error(`${what}: HTTP ${result.status} ${result.text.slice(0, 300)}`);
  }
  return result.json;
}

// Jira answers 200 to a wrong password only for some resources; /myself is a plain check.
const me = expect(await call("GET", "/rest/api/2/myself"), "sign in", 200);
console.log(`signed in as ${me.name}`);

// 1. Issue type (POST /issuetype adds it to the default issue type scheme; 409 if it exists).
let issueType = (await call("GET", "/rest/api/2/issuetype")).json?.find((t) => t.name === issueTypeName);
if (!issueType) {
  issueType = expect(await call("POST", "/rest/api/2/issuetype",
    { name: issueTypeName, description: "Seeded for the factory", type: "standard" }), "create issue type", 201);
}
console.log(`issue type "${issueTypeName}" id ${issueType.id}`);

// 2. Custom text field, put on the default screen so that it can be set when an issue is created.
let field = (await call("GET", "/rest/api/2/field")).json?.find((f) => f.custom && f.name === fieldName);
let fieldId = field?.id;
if (!fieldId) {
  const created = expect(await call("POST", "/rest/api/2/field", {
    name: fieldName,
    description: "One criterion per line (read by Factory:Jira:AcceptanceCriteriaField)",
    type: "com.atlassian.jira.plugin.system.customfieldtypes:textarea",
    searcherKey: "com.atlassian.jira.plugin.system.customfieldtypes:textsearcher",
  }), "create custom field", 201);
  fieldId = String(created.id).startsWith("customfield_") ? String(created.id) : `customfield_${created.id}`;
  // The 11.2.1 spec says 204, the 9.12 reference 201; Jira 9.12.42 answers 200 with the body "CREATED".
  expect(await call("POST", `/rest/api/2/screens/addToDefault/${fieldId}`), "add field to default screen", 200, 201, 204);
}
console.log(`custom field "${fieldName}" id ${fieldId}`);

// 3. Project.
const existing = await call("GET", `/rest/api/2/project/${projectKey}`);
if (existing.status === 404) {
  expect(await call("POST", "/rest/api/2/project", {
    key: projectKey,
    name: "Factory sandbox",
    projectTypeKey: "business",
    projectTemplateKey: "com.atlassian.jira-core-project-templates:jira-core-project-management",
    lead: user,
  }), "create project", 201);
} else {
  expect(existing, "read project", 200);
}
console.log(`project ${projectKey}`);

// 4. A project made from a template gets its own issue type scheme and screens, not the defaults
// that steps 1 and 2 changed. Add the issue type to the project's scheme (found by its associations)...
// The list leaves out the issue types even with expand=issueTypes (Jira 9.12.42); the single scheme has them.
const schemes = expect(await call("GET", "/rest/api/2/issuetypescheme"), "list issue type schemes", 200).schemes;
for (const { id: schemeId } of schemes) {
  const projects = expect(await call("GET", `/rest/api/2/issuetypescheme/${schemeId}/associations`), "read scheme associations", 200);
  if (!projects.some((p) => p.key === projectKey)) continue;
  const scheme = expect(await call("GET", `/rest/api/2/issuetypescheme/${schemeId}?expand=issueTypes,defaultIssueType`), "read issue type scheme", 200);
  const ids = (scheme.issueTypes ?? []).map((t) => t.id);
  if (!ids.includes(issueType.id)) {
    expect(await call("PUT", `/rest/api/2/issuetypescheme/${scheme.id}`, {
      name: scheme.name,
      ...(scheme.defaultIssueType ? { defaultIssueTypeId: scheme.defaultIssueType.id } : {}),
      issueTypeIds: [...ids, issueType.id],
    }), "add issue type to the project's scheme", 200);
  }
  console.log(`issue type scheme "${scheme.name}" has "${issueTypeName}"`);
}
// ...and the field to the project's screens. The REST API does not say which screens a project uses;
// the templates name them "<KEY>: …", so this goes by name.
for (const screen of expect(await call("GET", "/rest/api/2/screens"), "list screens", 200)) {
  if (!screen.name.startsWith(`${projectKey}:`)) continue;
  const tabs = expect(await call("GET", `/rest/api/2/screens/${screen.id}/tabs`), "list screen tabs", 200);
  const onScreen = (await Promise.all(tabs.map((t) => call("GET", `/rest/api/2/screens/${screen.id}/tabs/${t.id}/fields`))))
    .some((r) => (r.json ?? []).some((f) => f.id === fieldId));
  if (!onScreen && tabs.length > 0) {
    expect(await call("POST", `/rest/api/2/screens/${screen.id}/tabs/${tabs[0].id}/fields`, { fieldId }), "add field to project screen", 200);
  }
  console.log(`screen "${screen.name}" has "${fieldName}"`);
}

// 5. Personal access token, the factory's bearer token. UNVERIFIED: request and response shape
// follow Atlassian's PAT documentation and the plugin's own page, not the REST spec.
const pat = await call("POST", "/rest/pat/latest/tokens", { name: `factory-${Date.now()}`, expirationDuration: 90 });
const token = pat.status === 201 || pat.status === 200 ? pat.json?.rawToken : null;

console.log(`
Done. Point the factory at it (https needs the proxy, docs/jira-sandbox.md):
  Factory:IssueTracker=Jira
  Factory:Jira:BaseUrl=https://localhost:2991/jira
  Factory:Jira:FeatureIssueType=${issueTypeName}
  Factory:Jira:AcceptanceCriteriaField=${fieldId}
  Factory:JiraProjectKey=${projectKey}
${token ? `Personal access token (shown once, store it with: dotnet run --project src/Factory.Web -- secrets set jira-token <last valid day>):\n  ${token}`
  : `No token created (HTTP ${pat.status}): make one in the browser, Profile > Personal Access Tokens.`}
`);
