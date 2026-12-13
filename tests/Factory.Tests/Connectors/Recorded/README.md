# Recorded responses

Response bodies the connector tests replay, one folder per system. They are
**built from the vendors' documentation** (field names, types and example
values from the OpenAPI specs and REST references listed in
`docs/api-notes.md`), not captured from a live server: no customer system is
reachable while the framework is developed.

When the team has access to its own Jira, Bitbucket and TeamCity, replace a
file with a real (anonymised) response of the same call and keep the test
green — that is the cheapest way to catch a difference between the docs and
the installed version. Never commit a response that contains a token, an
e-mail address or customer code.

**Jira** (`jira/`) is recorded from a real Jira 9.12.42: `tools/jira-sandbox/record.mjs`
builds project ACME in the local sandbox (docs/jira-sandbox.md), makes each call the tests
make and writes the answers. Only the base URL (`https://jira.example.test`) and the
acceptance criteria field id (`customfield_10200`) are replaced; the users are sandbox users
with `example.test` addresses. Ids, times and type ids are Jira's, so a new recording can
change values the tests assert (comment ids, the comment time, createmeta type ids).
`sso-login-page.html` is not Jira's and stays hand-written.

**Bitbucket** (`bitbucket/`) is recorded from a real Bitbucket 10.5.4:
`tools/bitbucket-sandbox/record.mjs` builds repository ACME/thermostat from `samples/demo-repo`
in the local sandbox (docs/bitbucket-sandbox.md), makes each call the tests make with an HTTP
access token and writes the answers. Only the base URL (`https://bitbucket.example.test`) is
replaced; the user is the sandbox user `svc-software-factory` with an `example.test` address.
Commit ids are fixed by the script; times and comment ids are Bitbucket's.

**TeamCity** (`teamcity/`) is recorded from a real TeamCity 2026.2.3:
`tools/teamcity-sandbox/record.mjs` creates the AI run build configuration in the local sandbox
(docs/teamcity-sandbox.md), queues, runs, cancels and pauses builds as the tests do with an
access token and writes the answers. Only the base URL (`https://teamcity.example.test`) is
replaced. Build ids are TeamCity's (4 queued, 6 finished in this recording).

GitHub is still built from documentation.
