# ADR-0021: The same backend runs on a Windows Server as a service for the team

- **Status:** Accepted
- **Date:** 2026-12-07
- **Requirements:** REQ-018, QUAL-005, QUAL-010

## Context

`docs/IMPLEMENTATION.md` targets one laptop per team with no server and no
login. Teams also want to run the factory centrally on a Windows Server, used by
several developers in the browser, without a second code base.

## Decision

- `Factory:Hosting=Server` runs the same backend as a Windows Service
  (`UseWindowsService`) under a group managed service account.
- Kestrel serves HTTPS only, with a certificate from the machine store; the
  backend also serves the built UI (ADR-0019).
- Users sign in with Windows authentication (Negotiate). Only members of the AD
  group in `Factory:Server:AllowedGroup` get in. The audit log records the
  signed-in user, not the service account.
- Writes need the `X-Factory-Request` header (ADR-0019); CORS is off.
- Data lives under `%ProgramData%\SoftwareFactory` with ACLs for the service
  account and administrators. Secrets use DPAPI-NG bound to the gMSA (QUAL-005).
- `deploy/windows-server/install.ps1` publishes, creates the folder, the service,
  the firewall rule and `appsettings.Production.json`.
- Agent code runs as the service account (RISK-001, RISK-004). On a server the
  TeamCityExecutor, or a separate low-privilege executor account, is the
  recommended setup.

This supersedes the "no server" and "no login" statements of the brief's target
host for teams that choose a server; the laptop remains the default.

## Alternatives

- IIS with the ASP.NET Core module: more moving parts for one app; the hosted
  night scheduler would also depend on IIS application pool recycling.
- A container on Linux: possible later; Windows authentication and DPAPI-NG are
  simplest on Windows.

## Consequences

- Windows authentication, Kestrel HTTPS and the Windows Service host must be
  verified and recorded in `docs/api-notes.md`; they cannot be tried in CI on Linux.
- Several users share one database, one night budget and one audit log.
