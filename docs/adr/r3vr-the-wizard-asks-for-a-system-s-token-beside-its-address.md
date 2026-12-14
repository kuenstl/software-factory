# ADR-r3vr: The wizard asks for a system's token beside its address

- **Status:** Accepted
- **Date:** 2026-12-14
- **Requirements:** REQ-017 (AC5.3), REQ-031 (AC6)
- **Amends:** ADR-0054 (which check the app asks before it stores a token)

## Context

The wizard asked for the Jira address and project key in its second step, but for the Jira token
only in its last step, in a list of all tokens. Someone setting up Jira had to remember to come
back for it.

Storing a token also felt broken. The app's `store_secret` ran the backend executable three times
in a row: `setup check` to see that the name is one the setup needs (ADR-0054), `secrets set`, and
`setup check` again for the new report. Each `setup check` also starts the agent tools it looks for
(`copilot --version`, `claude --version`, `claude auth status`). A token took many seconds to
store, while the page had already emptied the field and showed nothing. A person clicked again,
typed the token again, and saw it accepted only after a few tries.

## Decision

- **A system's token is asked for beside the system's address.** The Jira token sits under the Jira
  address and project key; the TeamCity token under the TeamCity address. "Save and continue" saves
  the settings first, as they decide which token a system needs and under what name, then stores
  each typed token, then answers the check. The page names the system ("Jira", "TeamCity"); the app
  finds the token's name in the check's `secrets` (the `for` of each). The last step still lists
  every token and whether it is stored, and stores the others (Bitbucket, GitHub, the Anthropic key).
- **The name is checked without the agent tools.** Before a token is stored, the app asks
  `setup check --without-agents` (REQ-017 AC5.2) instead of `setup check`, so a store waits for the
  agent tools only once, for the report after it.
- **The page shows the work.** The button reads "Storing…" or "Saving…" while the app works, and a
  typed token stays in its field until it is stored, so a failed store can be retried as it is.

## Alternatives

- **Keep the last report in the app and check names against it.** It would save a run of the
  backend, but the app would trust a report that may be out of date after settings changed.
- **Leave out the name check.** The check keeps the page from storing a secret the setup does not
  name; without the agent tools it is cheap.
- **A separate `setup tokens` command.** It would list the same tokens as
  `setup check --without-agents`, a second way to ask the same thing.

## Consequences

- Jira and TeamCity are set up in one place, and storing a token waits for one full check instead
  of two.
