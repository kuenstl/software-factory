## REQ-018: Hosting on Windows Server

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** Teams that do not want a laptop on overnight run the same factory centrally (ADR-0021).
- **Gherkin:** `Acceptance/Features/ServerHosting.feature`
- **Tests:** `Web/ServerHostingTests` (start checks, AD group policy, HTTPS-only endpoint on Kestrel, certificate lookup, DPAPI-NG descriptor)
- **Implementation:** `Factory.Web/Hosting/Server/*`, `Factory.Web/Program.cs` (default and fallback policy, service content root), `Factory.Web/Hosting/ProtectedSecretStore.cs` (`ProtectKeysWithDpapiNG`), `deploy/windows-server/install.ps1`, `deploy/windows-server/uninstall.ps1`

### User story

As a team lead, I want to install the factory on a Windows Server as a service, so that the whole team uses one factory in the browser and the night runs without a laptop.

### Acceptance criteria

1. One PowerShell script installs the factory as a Windows Service under a group managed service account, with its data under `%ProgramData%\SoftwareFactory`.
2. The service serves the web UI and the API over HTTPS only, with a certificate from `LocalMachine\My` (`Factory:Server:CertificateThumbprint`); there is no HTTP endpoint.
3. Users sign in with Windows authentication; only members of the configured AD group (`Factory:Server:AllowedGroup`) get in, everyone else gets 403, anonymous requests 401.
4. The audit log records the signed-in user for every action.
5. Writes without the `X-Factory-Request` header are refused (REQ-019 AC3).
6. Secrets are stored in the protected store (`Factory:Secrets=Protected`), its keys encrypted with DPAPI-NG for the service account and the server's administrators (`Factory:Server:KeyProtectionDescriptor`), never in `appsettings*.json`.
9. A server start without the group, the certificate thumbprint, the key protection descriptor or the protected store stops and names every missing setting (ADR-0037).
7. Stopping or restarting the service marks running runs as interrupted, as on a laptop (REQ-004).
8. An uninstall script removes the service and the firewall rule and keeps the data folder.

### Verification

AC2 to AC5 and AC9 run in CI (`ServerHosting.feature`, `Web/ServerHostingTests`); Windows authentication is replaced there by a test sign-in, because CI has no domain. AC7 is the night runner's recovery at start (REQ-004). AC1, AC6 and AC8 need a Windows Server in a domain: the scripts parse, and the calls marked `UNVERIFIED` in them are still to be tried (`docs/setup-windows-server.md`).

### Out of scope

- IIS hosting, load balancing, several instances on one database.
- Running the build-agent executor's AI builds (TeamCity, GitHub Actions) from the server.

### Open questions

- Whether verification and the CopilotSdkExecutor may run on the server at all, or only the BuildAgentExecutor (RISK-001, RISK-004).
