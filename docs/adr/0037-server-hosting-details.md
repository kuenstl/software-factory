# ADR-0037: Server hosting signs in with Negotiate and an AD role, on one HTTPS endpoint

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** REQ-018, QUAL-005, QUAL-010

## Context

ADR-0021 decided that the backend runs on a Windows Server as a service, with HTTPS,
Windows authentication, an AD group and DPAPI-NG. It left open how each is wired, how an
administrator stores tokens the service account can read, and how this is tested on the
Linux CI, which has no domain.

## Decision

- `Factory:Hosting=Server` reads `Factory:Server` (`AllowedGroup`, `Port`, default 443,
  `CertificateThumbprint`, `KeyProtectionDescriptor`). A missing setting, or
  `Factory:Secrets=Environment`, stops the start and names every problem.
- **Service.** `AddWindowsService` (does nothing outside the service control manager), and
  the content root is the executable's folder when the process is a service.
- **HTTPS only.** Kestrel has one endpoint, `ListenAnyIP(Port)` with `UseHttps` and the
  certificate from `LocalMachine\My` found by thumbprint, HTTP/1.1 only because Negotiate
  needs it. There is no HTTP endpoint to redirect from.
- **Sign-in.** `AddNegotiate()`. The default and the fallback authorization policy both
  require a signed-in user in the role `AllowedGroup`: `WindowsPrincipal.IsInRole` answers
  for the user's Windows groups. Anonymous requests get 401 with the Negotiate challenge,
  everyone else outside the group 403. The default policy matters: the API asks for it with
  `RequireAuthorization()`, and the fallback alone would let any signed-in user in.
- **Secrets.** The key ring of the protected store is encrypted with DPAPI-NG for the
  descriptor `KeyProtectionDescriptor`. The install script writes
  `SID=<service account> OR SID=S-1-5-32-544`, so the service and the administrators who
  run `secrets set` share the keys, and nobody else can read them.
- **Install.** `deploy/windows-server/install.ps1` publishes the backend with the UI into
  `%ProgramFiles%\SoftwareFactory`, creates `%ProgramData%\SoftwareFactory` with access for
  SYSTEM, the administrators and the service account only, copies `factory/`, writes the
  server settings into `appsettings.Production.json`, creates the service under the gMSA,
  opens the port and starts it. `uninstall.ps1` removes the service, the rule and the
  program folder and keeps the data.
- **Tests.** Negotiate needs Kestrel's connection items and a domain, so the acceptance
  tests remove its scheme and sign in with a test handler that turns groups into role
  claims. The HTTPS endpoint is tested with real Kestrel and a self-signed certificate.

## Alternatives

- **Kestrel's `Endpoints` configuration with a `Certificate` from the store.** Rejected:
  its schema could not be checked against the documentation, while `UseHttps` with an
  `X509Certificate2` is in the reference assemblies.
- **A `RequireRole` check in middleware.** Rejected: the authorization policy already
  gives 401 for anonymous and 403 for signed-in users outside the group.
- **DPAPI-NG for the service account alone.** Rejected: an administrator cannot run
  `secrets set` as a gMSA, so the tokens could not be stored.

## Consequences

- Windows authentication, the service account, DPAPI-NG and the scripts can only be tried on
  a Windows Server in a domain; the calls marked `UNVERIFIED` in the scripts and in
  `docs/api-notes.md` are to be checked there.
- Agent code and verification run as the service account (RISK-001, RISK-004); the
  build-agent executor on a server is not part of this decision.
