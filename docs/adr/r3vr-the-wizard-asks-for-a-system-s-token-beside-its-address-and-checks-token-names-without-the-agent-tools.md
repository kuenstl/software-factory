# ADR-r3vr: The wizard asks for a system's token beside its address and checks token names without the agent tools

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
`setup check` again for the new report. Each `setup check` also runs the agent tools it looks for
(`copilot --version`, `claude --version`, `claude auth status`). On Windows a token took many
seconds to store, while the page had already emptied the field and showed nothing. A person clicked
again, typed the token again, and saw it accepted only after a few tries.

## Decision

- **A system's token is asked for beside the system's address.** The Jira token sits under the Jira
  address and project key; the TeamCity token under the TeamCity address. "Save and continue" saves
  the settings first, as they decide which token a system needs and under what name, then stores
  each typed token, then answers the check. The page names the system ("Jira", "TeamCity"); the app
  looks up the token's name in `setup tokens` (the `for` of each token). The last step still lists
  every token and whether it is stored, and stores the others (Bitbucket, GitHub, the Anthropic key).
- **`setup tokens` prints only the tokens of the saved systems** and whether each is stored, without
  looking for the agent tools. The app checks a token's name against it instead of `setup check`, so
  storing a token runs the slow check once, for the report after it.
- **The page shows the work.** The button reads "Storing…" or "Saving…" while the app works, and a
  typed token stays in its field until it is stored, so a failed store can be retried as it is.

## Alternatives

- **Keep the last report in the app and check names against it.** It would save the extra run, but
  the app would trust a report that may be out of date after settings changed.
- **Leave out the name check.** The check keeps the page from storing a secret the setup does not
  name; a quick list keeps it cheap.
- **Look for the agent tools only once and cache them in the backend.** A cache in a short-lived
  command would need a file and a rule for when it is stale.

## Consequences

- Jira and TeamCity are set up in one place, and storing a token waits for one full check instead
  of two.
- The backend has one more `setup` word; `setup check` and `setup tokens` list the same tokens, as
  both use `RealModeReadiness.SecretsOf`.
