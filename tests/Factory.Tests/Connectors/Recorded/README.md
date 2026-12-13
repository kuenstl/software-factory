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
`sso-login-page.html` is not Jira's and stays hand-written. Bitbucket, GitHub and TeamCity
are still built from documentation.
