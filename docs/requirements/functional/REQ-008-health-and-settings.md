## REQ-008: Health and settings

- **Status:** Implemented
- **Milestone:** 9
- **Rationale:** Operators must see whether the factory can work tonight.

### User story

As an operator, I want connectivity, token expiry and the current configuration on one page, so that I can fix problems before the night.

### Acceptance criteria

1. Connectivity checks for Jira, Bitbucket, TeamCity and Copilot.
2. Token expiry dates with a warning 14 days before expiry.
3. The current factory configuration commit and the budgets.
4. Outside demo mode users authenticate with Windows authentication (Negotiate), restricted to a configurable AD group.
5. The connectivity checks are: Jira (the project's issues), Bitbucket (the repository's branches), TeamCity (reading a build), the source mirror (where it is, read-only: the page never fetches) and Copilot (its token is stored; a live session stays a manual check). Each check gives up after 10 seconds and shows the error message, never a token. The page can check again.
6. Token expiry dates are recorded with the secret by the operator (`secrets set --expires`); none of the three servers' expiry APIs is used. A token without a recorded date is listed as "not recorded"; a missing token as "not stored". In demo mode the tokens section says the fakes need none.
7. TeamCity and its token are checked and listed only when the TeamCity executor is configured, the Copilot token only when a Copilot executor is; a secrets provider that fails (for example an unreadable file) is shown as a problem on the page, not as an error of the page.
8. Outside demo mode the first mirror clone and the ticket sync run in the background after the factory has started, so the Windows service reports that it runs at once.
9. The factory refuses to start outside demo mode, naming the setting, when the AD group is missing, the Copilot SDK executor is disabled, the secrets provider is `Environment` (outside a development environment), the DPAPI-NG rule is missing, or a connector URL is not `https://`.

### Out of scope

- Editing tokens in the UI.

### Open questions

- None.
