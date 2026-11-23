# ADR-0017: Production hosting: Windows service under a gMSA, Negotiate with one AD group, Data Protection secrets, Bitbucket mirror

- **Status:** Accepted; startup sync, file permissions and the mirror amended by ADR-0018
- **Date:** 2026-11-23
- **Requirements:** REQ-008, REQ-009, QUAL-005, QUAL-010; RISK-005

## Context

Until milestone 9, production mode refused to start. The brief asks for secrets
providers (environment variables for development, a DPAPI-NG file bound to the gMSA
via ASP.NET Core Data Protection, a vault stub), Windows authentication with an AD
group, a health page with token expiry, the audit log page and a Windows Server
deployment guide. Production also needed a source mirror of Bitbucket (RISK-005).

## Decision

- **Windows service, Kestrel, HTTPS.** `AddWindowsService` (a no-op outside the
  service manager) and Kestrel with a certificate from the machine store. Outside
  demo mode every request that is not HTTPS gets 403 except `/healthz`; HSTS is on.
  IIS is not needed.
- **Negotiate, one AD group.** `AddNegotiate()`; the fallback authorization policy
  requires a signed-in member of `Factory:Authentication:AllowedGroup`, matched by
  name (`IsInRole`) or SID (`groupsid` claims). No roles inside the factory.
- **Secrets.** `Factory:Secrets:Provider` picks `Environment` (refused outside demo
  mode and development), `ProtectedFile` or `Vault`. `ProtectedFile` keeps a JSON
  file of values protected with Data Protection (purpose per secret name). Its key
  ring is encrypted with `ProtectKeysWithDpapiNG(rule, None)`, the rule naming the
  gMSA and, if wanted, the operators' group. The `secrets` command of the same
  executable stores values read from standard input and never prints them.
  `Vault` is a stub that reports every secret missing.
- **Token expiry is recorded, not discovered.** The operator stores the expiry date
  with the secret; the health page warns 14 days ahead. The servers' own token APIs
  differ and were not verified, so none is called.
- **Production mirror.** `GitSourceMirror` (Connectors) keeps a working clone at
  `Factory:SourceRepository` up to date: fetch by URL with the token in an
  environment-passed header, forced checkout, `git clean`, no hooks.
- **Start even when Jira or Bitbucket is down.** The startup sync and mirror
  refresh log their errors; the health page shows them.
- **Restricted data folder.** At startup the data folder is restricted to the
  service account, SYSTEM and Administrators (Windows) or mode 0700 (Linux);
  trajectories and the secrets file are written owner-only.

## Consequences

- Production needs the Copilot SDK executor: refinement and review run on it.
- Whoever the DPAPI-NG rule names can read every token; the guide recommends the
  gMSA plus a small operators' group.
- The UI over HTTP is gone outside demo mode, including the error page.
- Kerberos needs the SPN of the host name on the gMSA; without it browsers fall
  back to NTLM or prompt.
