# Local Jira sandbox

A Jira Data Center on your machine, without a customer licence, to run the Jira connector
against a real server (REQ-015, ADR-jch7). Not part of the product: the scripts are in
`tools/jira-sandbox/`.

## Licence

The Atlassian Plugin SDK starts Jira with a test licence for app developers, 5 users. That is
enough for the REST API. Atlassian also publishes timebomb licences for Data Center products
run without the SDK (3 hours, 10 users); they do not suit a sandbox you keep.
Source: [timebomb licences](https://developer.atlassian.com/server/framework/atlassian-sdk/timebomb-licenses-for-testing-server-apps/).
Whether a developer licence for Data Center still exists is not confirmed.

## Steps

1. Install JDK 17 and the [Atlassian Plugin SDK](https://developer.atlassian.com/server/framework/atlassian-sdk/install-the-atlassian-sdk-on-a-linux-or-mac-system/)
   (`atlas-run-standalone` on the path; on Ubuntu the signed apt repository
   `https://packages.atlassian.com/debian/atlassian-sdk-deb/ stable contrib`). The SDK's install page
   names only JDK 8; Jira 9.x needs 11 or 17. Tried on 2026-12-12: SDK 8.2.8 (AMPS 8.1.2) with
   OpenJDK 17.0.21 runs Jira 9.12.42. Set `JAVA_HOME` to the 17 JDK if a newer one is the default.
2. Install [Caddy](https://caddyserver.com/docs/install). The factory accepts only `https://`
   base URLs (QUAL-010), so Caddy puts TLS in front of Jira.
3. `tools/jira-sandbox/start-jira.sh` starts both. Jira listens on port 2990 (the SDK's default),
   Caddy on `https://localhost:2991`. Jira's home, database and logs are in
   `tools/jira-sandbox/work/amps-standalone-jira-<version>`; delete `work/` to start over. The first
   start downloads Jira and takes minutes (about six), later ones under a minute. The script pins
   Jira 9.12.42 (`JIRA_VERSION` overrides it) and passes the Java 17 module flags that Jira's own
   start script would set; see the comments in the script. The SDK stops Jira when its input ends,
   so run the script in a terminal (in the background: `sleep infinity | start-jira.sh`).
4. Trust Caddy's local CA, or the connector refuses the certificate. Either `caddy trust`
   (system store), or point .NET at Caddy's root certificate:
   `export SSL_CERT_FILE=<caddy data dir>/pki/authorities/local/root.crt` for the process that
   runs the factory. Never switch certificate checks off.
5. `node tools/jira-sandbox/seed.mjs` creates what the factory needs and prints the settings:
   issue type "Feature Request" (`Factory:Jira:FeatureIssueType`), a text field "Acceptance
   criteria" on the default screen (`Factory:Jira:AcceptanceCriteriaField`), project `SBX`
   (`Factory:JiraProjectKey`) and a personal access token. It signs in as `admin`/`admin` (the
   SDK default, **UNVERIFIED** here); `JIRA_URL`, `JIRA_USER`, `JIRA_PASSWORD`,
   `JIRA_PROJECT_KEY`, `JIRA_ISSUE_TYPE` and `JIRA_FIELD_NAME` override the defaults.
6. Store the token: `dotnet run --project src/Factory.Web -- secrets set jira-token <last valid day>`,
   set the values above, then `setup check` and the health page's Jira check.

The project comes from a template, so it has its own issue type scheme and screens. The script
adds the issue type to that scheme and the field to the project's screens as well as to the
defaults; without that the health page's project check reports the type missing and creating an
issue fails with "Field … cannot be set". Each run creates a new personal access token.

## Recording the test responses

`node tools/jira-sandbox/record.mjs` (after `seed.mjs`) rebuilds project ACME and records the
responses the Jira connector tests replay (`tests/Factory.Tests/Connectors/Recorded/jira`). It
creates three sandbox users (`factory-bot`, `fred`, `svc-software-factory`, password = name) with
Jira Software access: in the SDK's Jira, Jira Core grants no access, and a user who cannot sign in
soon gets a CAPTCHA that the REST API cannot pass. Making `Component/s` required has no REST
resource, so the script does it in the admin UI with Playwright and sets it back afterwards. Then run
the tests: values Jira assigns (ids, times) can change their expectations.

## When it does not start

- **Every URL answers 404** although the log says "jira started successfully": Jira itself failed;
  see `work/amps-standalone-jira-<version>/target/jira/home/log/atlassian-jira.log`. "cannot access
  class sun.util.calendar…" means the Java 17 module flags are missing.
- **Maven Central answers 429** (rate limit, on shared IP addresses): Maven 3.5 in the SDK saves the
  error text as the artifact. Delete the damaged files from `~/.m2/repository` (they contain
  "exceeded rate limits") and use a mirror of Central in `~/.m2/settings.xml`.

## What the script cannot do

Jira's REST API has no resource to create a workflow or to mark a field required (the 11.2.1
OpenAPI spec has `workflowscheme` and `issuetypescheme`, but no workflow or field configuration
create). To test a project that does not fit the factory, change it in the browser
(Administration > Issues):

- **Required field:** Field configurations > Default Field Configuration > "Acceptance
  criteria" > Required.
- **Custom workflow:** Workflows > Add workflow (copy "jira"), add a status or transition, then
  Workflow schemes > assign it to the issue type "Feature Request" of the project.

Then run the project check on the health page and see whether it reports the misfit.
