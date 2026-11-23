## REQ-018: Providers selected by configuration

- **Status:** Implemented
- **Milestone:** 10 (ADR-0019)
- **Rationale:** A team must be able to combine its own systems, e.g. Jira tickets with GitHub code, without code changes.

### User story

As an operator, I want to choose per system which provider the factory talks to, so that the factory fits our stack.

### Acceptance criteria

1. `Factory:Providers:Tickets` is `Jira` or `GitHub`, `Factory:Providers:Code` is `Bitbucket` or `GitHub`; they can be combined freely. The TeamCity and the GitHub Actions executors are enabled separately (`Factory:Executors:TeamCity:Enabled`, `Factory:GitHub:Actions:Enabled`).
2. The providers ship with the factory; no code is loaded from outside it at runtime (a "plugin" is a provider in `Factory.Connectors` behind the existing ports).
3. Outside demo mode, startup refuses an unknown provider name or a provider whose settings are missing, naming the setting.
4. Outbound writes are audited with system-neutral actions (`ticket.comment`, `ticket.subtask`, `ticket.move`, `code.push`, `code.pull-request`, `code.comment`, `code.delete-branch`, `build.trigger`, `workflow.dispatch`), with the provider named in the details.
5. The health page checks and lists the tokens of the providers that are configured.
6. Demo mode always uses the in-memory fakes, whatever the providers say.

### Out of scope

- Loading third-party plugin assemblies.

### Open questions

- None.
