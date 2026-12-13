## REQ-008: Health and settings

- **Status:** Implemented
- **Milestone:** 9
- **Rationale:** Operators must see whether the factory can work tonight.
- **Gherkin:** `Acceptance/Features/HealthAndSettings.feature`, `Acceptance/Features/ServerHosting.feature` (AC4)
- **Tests:** `Web/ConnectionChecksTests`, `Domain/TokenExpiryTests`, `Domain/AttentionTests` (AC2 in Needs you), `Web/ProtectedSecretStoreTests` (expiry dates, `secrets set|expires`), `Connectors/JiraClientTests`, `Connectors/BitbucketClientTests`, `Connectors/TeamCityClientTests`, `Connectors/GitHubConnectionTests` (the checks' calls), `Web/ServerHostingTests` (AC4), `Web/TokenEndpointTests` (AC5); Vitest `ui/src/lib/health.test.ts`; Playwright `ui/e2e/pages.spec.ts` (health)
- **Implementation:** `Factory.Core/Health/ConnectionCheck.cs`, `Factory.Core/Health/TokenExpiry.cs`, `Factory.Core/Domain/Attention.cs` (`RenewToken`), `Factory.Web/Hosting/ConnectionChecks.cs`, `Factory.Web/Hosting/TokenExpirySource.cs`, `Factory.Web/Hosting/TokenReplacement.cs` (AC5), `Factory.Web/Hosting/FactoryServiceCollectionExtensions.Health.cs` and one check per system in its own wiring file, `Factory.Web/Hosting/ProtectedSecretStore.cs` and `SecretsCommand.cs` (expiry dates, ADR-0078), `Factory.Connectors/Jira/JiraClient.cs`, `Factory.Connectors/Bitbucket/BitbucketClient.cs`, `Factory.Connectors/TeamCity/TeamCityClient.cs`, `Factory.Connectors/GitHub/GitHubConnection.cs` (`Check…Async`), `Factory.Web/Api/FactoryEndpoints.cs`, `ui/src/routes/health/+page.svelte`, `ui/src/lib/health.ts`

### User story

As an operator, I want connectivity, token expiry and the current configuration on one page, so that I can fix problems before the night.

### Acceptance criteria

1. Connectivity checks for every system the factory is wired to: the issue tracker (Jira or GitHub Issues), source control (Bitbucket or GitHub), the build server (TeamCity or GitHub Actions, only while the build-agent executor is on: `Factory:Executors:BuildAgent:Enabled`, because the check asks for the AI build configuration or workflow that executor starts) and the agent (Copilot, Claude). Each check makes one read-only call with the orchestrator's token and shows what the system answered (the signed-in Jira user, the repository, the AI build configuration or workflow) or why it failed (status, missing token, no answer within `Factory:ConnectionCheckTimeout`, 10 s by default). One failing check does not hold up the others. The checks run when the page opens and on "Check again", never with the rest of the page. The agent check looks at the agent tool on this machine (found, version, Claude CLI signed in) or, for the Anthropic API, at the stored key; it does not call the model. Demo mode checks its in-memory fakes.
2. Token expiry dates with a warning 14 days before expiry. The date is recorded when the token is stored (`secrets set <name> <yyyy-MM-dd>`, or `secrets expires <name> <yyyy-MM-dd>` for a stored one, ADR-0078). The page lists the tokens of the configured systems with their date and state: Valid, Expires soon (14 days or fewer left), Expired, Expiry not recorded, Not stored. An optional token that is not stored (the Copilot token, a GitHub token next to the GitHub CLI's sign-in) is not listed (ADR-sx4c). Never a value. A token that expires soon or has expired is also an item of Needs you ("Renew token", REQ-016).
3. Whether the factory configuration is valid, with its commit, and the budgets: the night window and the run budget (AI Credits, timeout, and tokens where a budget sets them, ADR-2ksp) of the default and of every run type. The page shows no implementation details such as connector class names.
4. Outside demo mode users authenticate: on a team server with Windows authentication (Negotiate), restricted to the configured AD group (`Factory:Server:AllowedGroup`, REQ-018); on the desktop with the token of the start (ADR-0030). Real mode refuses laptop hosting, which signs in everyone on the machine (REQ-031 AC2).
5. A listed token can be replaced from the page, with its new value and last valid day, in desktop and server hosting (ADR-sx4c). Only a listed token's name and a one-line value are accepted; demo mode refuses. The value is stored in the protected store and never shown, logged or audited; the audit log records `token.replace` with the user, the name and the date.

### Business rules

- The checks only read; none goes through the audited write path and none is recorded in the audit log.
- Replacing a token is not an outbound write; it is recorded in the audit log without its value.
- Every check's message names the system, the status and the secret, never a token.

### Out of scope

- Removing a token in the UI (`secrets remove` on the command line).
- Asking the systems for the expiry of the token in use (ADR-0078: not every system can tell).
- The BitLocker and git version checks of the laptop host (RISK-009); they wait for the laptop setup guide.

### Open questions

- None.
