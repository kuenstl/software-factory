## REQ-008: Health and settings

- **Status:** Proposed
- **Milestone:** 9
- **Rationale:** Operators must see whether the factory can work tonight.
- **Gherkin:** —
- **Tests:** —
- **Implementation:** —

### User story

As an operator, I want connectivity, token expiry and the current configuration on one page, so that I can fix problems before the night.

### Acceptance criteria

1. Connectivity checks for Jira, Bitbucket, TeamCity and Copilot.
2. Token expiry dates with a warning 14 days before expiry.
3. The current factory configuration commit and the budgets.
4. Outside demo mode users authenticate with Windows authentication (Negotiate), restricted to a configurable AD group.

### Out of scope

- Editing tokens in the UI.

### Open questions

- None.
