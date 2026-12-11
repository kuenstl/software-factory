# ADR-0056: The GitHub token from the GitHub CLI's sign-in

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-039, REQ-032, REQ-033, QUAL-001

## Context

GitHub Issues (ADR-0055), GitHub as source control (ADR-0034) and GitHub Actions (ADR-0035) all use one
GitHub token, `github-token`, from the protected store (ADR-0021). Teams on GitHub usually sign in with
the GitHub CLI already. They do not want to create, store and rotate one more personal access token.
The CLI documents `gh auth token`, which prints the token of the signed-in account for a host.

## Decision

- `Factory:GitHub:TokenSource` says where the GitHub token comes from. `GhCli` is the default; the other
  value is `Store`.
- With `GhCli`, `GhCliSecretProvider` wraps the configured secret store and answers only the name of the
  GitHub token:
  - It runs `gh auth token --hostname <host of Factory:GitHub:GitUrl>`, plus `--user` when
    `Factory:GitHub:GhUser` is set. It runs without a shell, with prompts off and a timeout.
  - It keeps the token in memory for a few minutes and never logs it.
  - When `gh` is missing or has no sign-in, it uses the stored `github-token`, so installations that stored
    one keep working.
  - When neither exists, the secret is missing, and the message says to run `gh auth login`.
- `Store` never runs `gh`. The Windows server installer sets it, because a service account has no `gh`
  sign-in (REQ-018).
- The health page says where the token came from, never the token. The first-run check lists
  `github-token` as optional with `GhCli`; it does not run `gh` itself.
- The token stays in the orchestrator like every other token. The leak check still guards `github-token`.

## Alternatives

- **Only the stored token.** Rejected: it is one more secret to manage for teams that are already signed in.
- **An OAuth device flow in the factory's UI.** Rejected for now: `gh auth login` already does it, and the
  factory would have to register an OAuth app for every GitHub Enterprise Server.
- **Only `gh`, no stored token.** Rejected: servers have no `gh` sign-in.

## Consequences

- A team on GitHub signs in with `gh` and starts the factory without storing a token.
- The `gh` token usually has wide scopes (`repo`, `read:org`, `gist`), wider than a fine-grained token
  needs, and its writes appear as the signed-in person. Teams that share a server store a fine-grained
  token and set `Store` (RISK-013).
- UNVERIFIED: that the `gh` OAuth token is accepted for the REST calls and for git over HTTPS just like a
  personal access token (it is documented as an OAuth token; not tried against a live GitHub).
