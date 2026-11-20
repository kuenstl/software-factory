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
