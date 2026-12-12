## REQ-031: Real mode

- **Status:** Implemented
- **Milestone:** 9
- **Rationale:** The factory has to work on the team's real Jira, Bitbucket and TeamCity, not only on the demo fakes (ADR-0033).
- **Gherkin:** `Acceptance/Features/RealMode.feature`, `Acceptance/Features/FirstRunSetup.feature` (AC6)
- **Tests:** `Web/RealModeTests` (setup checks, ticket sync errors and timeout, AC7 sync loop), `Web/RealModeReadinessTests`, `Web/SetupCommandTests` (AC6), `Connectors/JiraClientTests` (a body that is not JSON), `Web/ProtectedSecretStoreTests` (unreadable secret); Vitest `ui/src/lib/format.test.ts` (`ticketSyncText`); Playwright `ui/e2e/pages.spec.ts` (health)
- **Implementation:** `Factory.Web/Hosting/RealMode.cs`, `Factory.Web/Hosting/RealModeReadiness.cs`, `Factory.Web/Hosting/SetupCommand.cs`, `Factory.Web/Hosting/UserSettings.cs` (AC6), `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryProduction`), `Factory.Web/Hosting/TicketSync.cs` (`TrySyncAsync`, `TicketSyncLoop`, AC7), `Factory.Connectors/Http/RestCalls.cs` (`ReadAsync`), `Factory.Core/Secrets/ISecretProvider.cs` (`SecretUnreadableException`), `Factory.Web/Hosting/FactoryStartup.cs`, `Factory.Web/Api/FactoryEndpoints.cs`, `ui/src/routes/health/+page.svelte`

### User story

As a developer, I want to start the factory against our real Jira, Bitbucket and TeamCity, so that the night works on our tickets and our repository.

### Acceptance criteria

1. `Factory:Mode=Production` wires the real Jira DC, Bitbucket DC and TeamCity clients (REQ-015), the source mirror fetched from Bitbucket (REQ-021) and the Copilot agent for refinement, review and the night (REQ-014). It registers no fake, no canned agent and no demo sign-in.
2. Real mode needs a hosting that signs people in. With `Factory:Hosting=Laptop`, which signs in every request from this machine as the demo user, the start stops.
3. Real mode reads the tokens only from the protected secret store (`Factory:Secrets=Protected`, QUAL-005). With the `FACTORY_SECRET_*` environment variables the start stops.
4. Real mode needs the Copilot SDK executor (`Factory:Executors:CopilotSdk:Enabled`) or the Claude executor (`Factory:Executors:Claude:Enabled`, REQ-014 AC16, ADR-0039), because the refinement chat and the review need an agent. Without it the start stops. On a desktop backend the TeamCityExecutor is refused too, because TeamCity agents cannot reach a loopback backend for their bundle (ADR-0030).
5. A start that stops names every problem of the setup at once. A Jira problem at start does not stop the start: Jira cannot be reached, answers with an error or with something that is not Jira's JSON (e.g. a sign-in page), or does not answer within `Factory:StartupSyncTimeout` (10 s by default). The same holds for a token that is not stored or cannot be decrypted. The last ticket snapshots stay, and the health page shows why the sync failed. After a good sync it shows how many tickets were synced, and when.

6. `Factory.Web setup check` names, without starting, everything real mode still needs on this machine: the issue tracker, source control, build server, agent and the tokens of those choices (stored or not, never their values), and the hosting problems of AC2–AC4. It reads what this machine sets (the data folder's `settings.json`, environment variables, arguments), not the bundled demo settings, and creates no file. It names the settings the wizard writes that an environment variable or argument overrides, and is not ready while one of them is `Factory:Mode`. With GitHub Issues as the tracker (REQ-039) it asks for the GitHub token, not the Jira token. `Factory.Web setup save` stores the non-secret settings in `settings.json` and refuses an address that is not `https://` and any field it does not know (REQ-017 AC5, ADR-0054).

7. While the backend runs it syncs the tickets again every `Factory:TicketSyncInterval` (1 minute by default; zero turns it off, ADR-0079), so an issue created, changed or deleted in the tracker shows up without a restart. Each sync waits at most `Factory:StartupSyncTimeout` and fails as AC5 describes. A sync that changes no ticket saves nothing and records no audit entry.

### Business rules

- Demo mode is unchanged (REQ-001).
- Server hosting (REQ-018) is the second hosting for real mode (ADR-0037).

### Out of scope

- Connectivity checks and token expiry on the health page (REQ-008).
- Scenario bindings for a customer repository (REQ-013, open question there).

### Open questions

- None.
