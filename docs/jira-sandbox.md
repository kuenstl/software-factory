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
   (`atlas-run-standalone` on the path). The SDK's install page names only JDK 8; Jira 9.x needs
   11 or 17. **UNVERIFIED:** the combination of a current SDK and JDK 17.
2. Install [Caddy](https://caddyserver.com/docs/install). The factory accepts only `https://`
   base URLs (QUAL-010), so Caddy puts TLS in front of Jira.
3. `tools/jira-sandbox/start-jira.sh` starts both. Jira listens on port 2990 (the SDK's default),
   Caddy on `https://localhost:2991`. Jira's home, database and logs are in
   `tools/jira-sandbox/work/amps-standalone`; delete `work/` to start over. The first start
   takes minutes.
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
