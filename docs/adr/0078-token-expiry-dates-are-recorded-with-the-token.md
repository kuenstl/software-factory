# ADR-0078: Token expiry dates are recorded with the token

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-008, QUAL-005

## Context

REQ-008 AC2 asks for the expiry date of every token the orchestrator holds, with a warning 14 days
before. The systems differ in what they tell a client about the token it sends:

- Jira DC lists a user's personal access tokens with their expiry (`/rest/pat/latest/tokens`), and
  TeamCity lists the current user's tokens (`/app/rest/users/current/tokens`), but neither says
  which of the listed tokens is the one in the request. A user with two tokens would get the wrong
  date, and the earliest of them would warn about a token the factory does not use.
- Bitbucket DC's HTTP access tokens are listed per user, project or repository; a project or
  repository token has no user to ask with.
- GitHub sends an expiry header on some responses, for some token types; the documentation pages
  that could be fetched do not describe it.
- An Anthropic API key and the agents' own logins have no expiry a client can read.

Whoever creates a token sees its expiry date in the system's UI at that moment.

## Decision

- The person who stores a token records its last valid day with it:
  `Factory.Web secrets set <name> <yyyy-MM-dd>` (value on standard input), or later
  `Factory.Web secrets expires <name> <yyyy-MM-dd|none>`. `secrets list` shows the dates.
- The date is a plain-text file `<name>.expires` beside the encrypted `<name>.secret` in the
  protected store. It is not secret. Storing a token again without a date forgets the old date, as
  it belonged to the replaced token; removing a token removes its date.
- The health page lists the tokens real mode needs for the configured systems (the same list as
  `setup check`, REQ-031 AC6) with their dates and a state: Valid, Expires soon (14 days or fewer
  left, counting today), Expired, Expiry not recorded, Not stored. Demo mode lists none.
- A token that expires soon or has expired is also an item of Needs you ("Renew token"), listed
  with the configuration problems before the four stages (REQ-016).

## Alternatives

- Ask each system for the expiry: not possible for every system, and where possible the answer may
  name another token of the same user (see Context).
- Keep the dates in `settings.json`: the date would outlive a token stored again under the same name,
  and the wizard's file would hold something only `secrets set` knows.
- Warn on a 401 only: that is the failure the warning exists to prevent.

## Consequences

- A date is only as right as what the person typed. A token stored without a date shows "Expiry not
  recorded" and never warns; the health page then says how to record the date.
- The desktop app's first-run wizard stores tokens without a date for now; the date can be recorded
  with `secrets expires` afterwards.
- Should a system later name the expiry of the token in the request, its connectivity check can fill
  in the date where none was recorded.
