## REQ-010: Factory configuration

- **Status:** Implemented
- **Milestone:** 3
- **Rationale:** Participants change behaviour through versioned files, not code.
- **Gherkin:** `Acceptance/Features/FactoryConfiguration.feature`, `Acceptance/Features/RunStart.feature`
- **Tests:** `Configuration/FactoryConfigLoaderTests`, `Configuration/RunTypeChooserTests`, `Configuration/PromptTemplateTests`, `Web/GitConfigVersionSourceTests`, `Web/DemoModeTests` (health page)
- **Implementation:** `Factory.Core/Configuration/*`, `Factory.Web/Hosting/GitConfigVersionSource.cs`, `Factory.Web/Hosting/FactoryConfigSource.cs`, `ui/src/routes/health/*`, `factory/`

### User story

As a workshop participant, I want to change prompts, run types, risk zones and budgets in `factory/`, so that I can improve the factory without changing code.

### Acceptance criteria

1. The orchestrator loads and validates `factory/` (prompts, refinement, review, `risk-zones.yaml`, `run-types.yaml`, `budgets.yaml`, the optional `sub-issues.yaml` and the optional `planning-tools.yaml`) per run.
2. It stores the git commit of `factory/` with every run.
3. Prompt templates use placeholders (`{{ticket.key}}`, `{{spec}}`, `{{definitionOfDone}}`, `{{impactFiles}}`); each template states goal, constraints, definition of done and what to do when blocked (write an open question into the run report, do not guess).
4. The folder is read again for every bundle (`Factory:ConfigDirectory`); an edit takes effect without a restart.
5. Validation reports every problem at once, with the file (and the line for YAML syntax errors): a missing required file, invalid YAML or an unknown key, a risk tier other than `high`, `medium`, `low`, a run type whose prompt folder, default prompt version or skill file does not exist, a budget that is not positive, a night window that is not `HH:mm`, a template without one of the sections `## Goal`, `## Constraints`, `## Definition of done`, `## When blocked`, and a placeholder the renderer does not know. No bundle is built from an invalid configuration.
6. The recorded commit is the last commit that touched `factory/`; when `factory/` has uncommitted changes the commit is suffixed `-dirty`, and when the folder is not in a git repository it is `unversioned`.
7. The health page shows the configuration folder, its commit and the validation result.
8. The repository's own `factory/` passes validation.
9. A run type may name a `model`; the bundle's `run.json` carries it and the executor asks for it instead of its own configured model (REQ-014 AC15). Without it the executor's setting applies. A model that is empty or contains a space is a problem.
10. A run type may list `issueTypes`: the Jira issue types whose plans start it (ADR-0051). `run-types.yaml` may name a `defaultRunType` for the other issue types. A ticket's run type is the run type not at autonomy `report` that lists its issue type (ignoring case), else `defaultRunType` when it is not at autonomy `report`, else the first run type not at autonomy `report`. An issue type listed by two run types, an empty issue type and an unknown `defaultRunType` are problems.
11. `sub-issues.yaml` is optional (ADR-d6mj): `from` is `plan-tasks`, `rules` or `none` (default `plan-tasks`) and `minTasks` a positive number (default 2); they decide which sub-issues a plan's approval writes (REQ-034 AC16). Without the file the defaults apply; any other `from`, or a `minTasks` that is not positive, is a problem.
12. `planning-tools.yaml` is optional (ADR-zw5m): `allowedTools` and `deniedTools` decide which tools the planning agent may use in research, plan and split (REQ-034 AC17). `allowedTools` lists `read` or `shell(<command>)` (default `read`); `deniedTools` lists the same, `shell`, `write` and `url` (default none). Without the file, or without `allowedTools`, the agent may only read. `write` or a bare `shell` (every command) in `allowedTools`, an empty entry and any other entry are problems: the planner runs in the orchestrator's source mirror, on the machine that holds the tokens (ADR-34y8).

### Business rules

- Placeholders: `{{ticket.key}}`, `{{ticket.summary}}`, `{{spec}}`, `{{impactFiles}}`, `{{definitionOfDone}}`, `{{testCommand}}`, `{{runType}}`, `{{promptVersion}}`, `{{runHistory}}` (REQ-029), `{{runTypes}}` (every run type as `- name: description`, REQ-028).
- Values that come from tickets, specs, the repository or earlier runs (`ticket.summary`, `spec`, `impactFiles`, `runHistory`) are inserted as delimited untrusted data (QUAL-004); the others come from the configuration itself.
- `{{definitionOfDone}}` lists the run type's test command first, then its `definitionOfDone` items.
- A run type's budget overrides the defaults in `budgets.yaml` field by field.
- A run budget is `maxAiCredits` (GitHub AI Credits), `timeoutMinutes` and optionally `maxTokens` (ADR-2ksp). The old key `maxPremiumRequests` is read and ignored, so a copy of `factory/` from before keeps loading.
- Skills of a run type are files under `factory/skills/`, listed in `run-types.yaml` (the bundle's `skills/` folder needs a source; the brief's layout lists only the reviewer's skills).

### Out of scope

- A plugin system.
- Using `risk-zones.yaml` (milestone 7) or the night window (milestone 6); they are only loaded and validated here.
- Tool names are passed through as written; whether an executor understands them is checked in milestones 4 and 8.

### Open questions

- None.
