# ADR-0018: Production hosting after review: background startup sync, shared file access, a mirror agents cannot turn against the token

- **Status:** Accepted
- **Date:** 2026-11-23
- **Requirements:** REQ-008, QUAL-005, QUAL-010; RISK-001
- **Amends:** ADR-0017 (startup sync, restricted files, source mirror)

## Context

A review of milestone 9 found that a deployment following the guide would fail.
Files restricted by an operator running `secrets set` locked the service out, and
restricting the data folder needed rights the guide did not grant. Agent code,
which runs as the gMSA, could read the Bitbucket token through the mirror's git
config or hooks. A long first clone kept the Windows service from reporting that
it runs, and a cancelled git command kept running after the mirror's lock was
released. The guide also told operators to pipe tokens, which PowerShell writes to
its history file.

## Decision

- **Files keep named accounts, not only the current one.** Restricted files and
  folders allow the current account, `Factory:ServiceAccountSid`,
  `Factory:OperatorsGroupSid`, SYSTEM and Administrators. Failing to restrict is a
  logged warning, not a failed start. The guide grants the gMSA Full control.
- **Background startup sync.** Outside demo mode the mirror refresh and the ticket
  sync run in a hosted service (`StartupSync`) after the host has started.
- **The mirror is distrusted.** Before every refresh its git config is replaced by
  a known one. Hooks never run, and fsmonitor is off for every command. The token
  goes only to `clone` and `fetch`. A folder without a `.git` folder is removed and
  cloned again. Cancelled git commands are killed with their child processes
  before the lock is released.
- **The health page only looks.** `ISourceMirror.PeekAsync` reports the mirror's
  commit without fetching. TeamCity and Copilot appear only when an executor uses
  them, and a failing secrets provider is shown, not thrown.
- **Tokens are typed at a hidden prompt.** `secrets set` prompts without echo; the
  guide no longer pipes literal tokens.
- **A plain-HTTP probe endpoint** in the sample configuration, answering only
  `/healthz`.

## Consequences

- Right after a first start, the health page may say the mirror is not cloned yet.
- Operators who are not administrators need `Factory:OperatorsGroupSid` set and the
  group in the DPAPI-NG rule.
- Agent code can still change files in the data folder, for example the database
  (RISK-001); the mirror no longer turns that into a leak of the Bitbucket token.
