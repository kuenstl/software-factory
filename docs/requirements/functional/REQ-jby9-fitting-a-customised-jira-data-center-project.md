## REQ-jby9: Fitting a customised Jira Data Center project

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** Jira DC projects are rarely stock. Issue types are renamed or translated ("Unteraufgabe"), field configurations make custom fields required (Components, Team, a product select), Epics need an Epic Name, and every team has its own workflow. Before this, the factory created issues with project, summary, description and type only, synced every issue of the project, matched sub-tasks by the English name and never moved an issue: on a customised project an approval failed with a 400, the factory's own sub-tasks came back as tickets and the board did not show what the factory was doing.
- **Gherkin:** `Acceptance/Features/JiraProjectFit.feature`
- **Tests:** `Connectors/JiraClientTests` (sync filter, sub-task flag, extra fields, Epic Name and Epic Link, acceptance criteria, issue types, transitions, project check), `Connectors/JiraOptionsTests`, `Connectors/Contracts/IssueTrackerContract` (issue types, transitions), `Web/TicketSyncTests` (sub-tasks by flag), `Web/WorkflowTransitionTests`, `Refinements/FeatureIssueTypeTests`, `Architecture/ArchitectureTests` (transitions only through the OutboundWriter)
- **Implementation:** `Factory.Core/Ports/IIssueTracker.cs` (`NewIssue`, `FeatureIssueTypes`, `StatusFor`, `TransitionAsync`, `Issue.IsSubTask`), `Factory.Core/Outbound/OutboundWriter.cs` (`MoveJiraIssueAsync`), `Factory.Connectors/Jira/*` (`JiraOptions`, `JiraClient`, `JiraProjectCheck`), `Factory.Connectors/Fakes/InMemoryJira.cs`, `Factory.Connectors/GitHub/GitHubIssueTracker.cs`, `Factory.Web/Hosting/TicketSync.cs`, `Factory.Web/Hosting/RefinementService.cs`, `Factory.Web/Hosting/NightRunner.cs`, `Factory.Web/Hosting/WorkflowTransitions.cs`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.Jira.cs`, `ui/src/lib/components/RefinementChat.svelte`

### User story

As a team on Jira Data Center with its own issue types, required fields and workflow, I want to tell the factory how our project is set up, and to see before anyone approves a spec whether it fits, so that approvals create issues Jira accepts, sub-tasks stay sub-tasks and our board shows what the factory does.

### Acceptance criteria

1. **Sub-tasks by Jira's flag:** the ticket sync leaves out every issue whose type Jira marks as a sub-task type (`issuetype.subtask`), whatever the type is called ("Sub-task", "Unteraufgabe", "Technical task"). It no longer compares the type's name with "Sub-task".
2. **Which issues are tickets:** `Factory:Jira:Jql` adds a JQL condition to the ticket sync's search, e.g. `statusCategory != Done AND issuetype not in (Epic)`. The search is `project = "KEY" AND (<condition>) ORDER BY key ASC`; without a condition it is the whole project, as before. A condition with `ORDER BY` is refused at start. An issue the condition no longer matches leaves the ticket list like a deleted one (REQ-039 AC12).
3. **Fields a project requires:** `Factory:Jira:FeatureFields` and `Factory:Jira:SubTaskFields` give values for further fields of the issues the factory creates, keyed by field id, each value written as the JSON Jira's REST API takes for that field, e.g. `"components": "[{\"name\":\"Backend\"}]"` or `"customfield_10300": "{\"value\":\"Thermostat\"}"`. A value that is not JSON, and a field the factory sets itself (project, summary, description, issue type, parent), are refused at start, naming the key.
4. **The issue type of a new feature:** `Factory:Jira:FeatureIssueTypes` lists the types a new feature can be created as (e.g. `Story`, `Bug`, `Task`), the default first; without it the one type is `Factory:Jira:FeatureIssueType` (default `Story`). With more than one, the draft of a new feature offers them beside its name until an approval has written to Jira, and the approval creates the issue as the chosen type, so its run type follows (REQ-010 AC10). A type that is not listed is refused. GitHub Issues has no issue types and offers none.
5. **Epics and acceptance criteria:** when a new feature is created as `Factory:Jira:EpicIssueType` (default `Epic`) and `Factory:Jira:EpicNameField` is set, that field gets the feature's name. When it is created as another type, `Factory:Jira:EpicLinkField` is set and the feature's context holds a Jira epic, the new issue is linked to the first such epic. When `Factory:Jira:AcceptanceCriteriaField` is set, the new issue gets the refined rules in it, one per line, as the sync reads them back.
6. **Moving tickets in the workflow:** `Factory:Jira:Workflow:SpecApproved`, `RunStarted` and `PullRequestOpened` name the status a ticket moves to when its spec is approved, when a run that may change code starts for it (not a report run, and not a review fix that adds a commit to an open pull request, REQ-nj7d), and when a run opened its pull request. The factory moves it by the transition from its current status whose target is that status (by name, ignoring case); an issue already there is left alone. A step without a status moves nothing and writes nothing to the audit log. A move goes through the one outbound write path and is audited (QUAL-006); a move that fails (no such transition from the current status, a transition screen with required fields, Jira down) is audited as failed and logged, and never fails the approval or the run.
7. **The project check:** the health page's Jira check signs in as before and then reads the project's create metadata (`createmeta`). It fails, naming each problem, when the project or a configured issue type does not exist or cannot be created by the factory's user, when `SubTaskIssueType` is not a sub-task type or a feature type is one, when a required field without a default value of an issue type the factory creates is not given by the factory or by `FeatureFields` / `SubTaskFields`, when a configured field (acceptance criteria, Epic Name, Epic Link, an extra field) is not on the create screen of an issue type that needs it, and when `Factory:Jira:Jql` is not valid JQL. Otherwise it names the user and the types it checked.

### Business rules

- Only the orchestrator reads and writes these settings and holds the Jira token (QUAL-001); executors see none of it.
- Field values are written as configured; the factory does not convert them. The project check names the field and Jira's own message when Jira refuses a value.

### Out of scope

- Choosing a new feature's epic, components or other fields in the UI: they come from the configuration or, for the epic, from the context.
- Transition screens with required fields: a transition that needs input fails and is audited as failed.
- Advanced Roadmaps' "Parent Link" hierarchy above epics.
- Workflow steps for GitHub Issues (open and closed only): the factory moves nothing there.

### Open questions

- None.
