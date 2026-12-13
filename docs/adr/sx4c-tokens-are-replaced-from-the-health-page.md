# ADR-sx4c: Tokens are replaced from the health page

- **Status:** Accepted
- **Date:** 2026-12-13
- **Requirements:** REQ-008

## Context

ADR-0078 stores a token and its last valid day with `Factory.Web secrets set` on the command line.
The health page warns 14 days before a token expires, but then sends the operator to a shell on
the machine that runs the factory, with the right data folder and user. On the desktop app that is
the bundled sidecar; on the team server it is a service account. Renewing a Jira or TeamCity token
is the most common thing an operator does on that page.

The page also listed optional tokens that are not stored (the Copilot token, a GitHub token next to
the GitHub CLI's sign-in) as "Not stored (optional)", although nothing is missing. The first-run
wizard already leaves them out.

## Decision

- `PUT /api/health/tokens/{name}` with `{ value, expiresOn }` stores a token and its last valid day
  in the protected store, in desktop and server hosting. Like every write it needs the
  `X-Factory-Request` header and a signed-in user (on the server, the configured AD group).
- Only a token the health page lists for the configured systems is accepted, its value on one line,
  as `secrets set` reads it. Demo mode and a store other than the protected one refuse (409).
- The value is never returned, logged or put in the audit log. The audit log records
  `token.replace` with the user, the secret's name and the date.
- The health page lists required tokens and stored optional ones; an optional token that is not
  stored is left out. Each row has "Replace", a form with the value and the last valid day.
- The `secrets` command stays for scripts and for servers without a browser.

## Alternatives

- Keep the CLI only: the page names the problem but cannot fix it, and the server's service account
  is hard to reach.
- Record only the date in the UI: the date mostly changes because the token is replaced.

## Consequences

- Anyone who may use the factory may replace its tokens. On a team server that is the configured AD
  group, the same people who already start runs that write to Jira and Bitbucket with those tokens.
- The token crosses the network once, from the browser to the backend: over the desktop's loopback
  connection, or over the server's HTTPS.
