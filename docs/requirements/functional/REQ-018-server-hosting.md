## REQ-018: Hosting on Windows Server

- **Status:** Proposed
- **Milestone:** 10
- **Rationale:** Teams that do not want a laptop on overnight run the same factory centrally (ADR-0021).

### User story

As a team lead, I want to install the factory on a Windows Server as a service, so that the whole team uses one factory in the browser and the night runs without a laptop.

### Acceptance criteria

1. One PowerShell script installs the factory as a Windows Service under a group managed service account, with its data under `%ProgramData%\SoftwareFactory`.
2. The service serves the web UI and the API over HTTPS only.
3. Users sign in with Windows authentication; only members of the configured AD group get in, everyone else gets 403, anonymous requests 401.
4. The audit log records the signed-in user for every action.
5. Writes without the `X-Factory-Request` header are refused (REQ-019 AC3).
6. Secrets are stored with DPAPI-NG for the service account, never in `appsettings*.json`.
7. Stopping or restarting the service marks running runs as interrupted, as on a laptop (REQ-004).
8. An uninstall script removes the service and the firewall rule and keeps the data folder.

### Out of scope

- IIS hosting, load balancing, several instances on one database.

### Open questions

- Whether verification and the CopilotSdkExecutor may run on the server at all, or only the BuildAgentExecutor (RISK-001, RISK-004).
