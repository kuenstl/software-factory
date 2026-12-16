# factory/ — the team's factory configuration

Participants change the factory's behaviour here, not in code (REQ-010). The
orchestrator reads this folder for every run, validates it and stores the git
commit of this folder with every run (`-dirty` when there are uncommitted
edits). The health page shows the validation result.

| File | What it does |
| --- | --- |
| `run-types.yaml` | Run types: prompt, test command, definition of done, tools, protected paths, patch size, skills, budget, autonomy level, fail-to-pass or pass-to-pass verification, mutation testing and its threshold (`mutationTesting`, `mutationThreshold`, REQ-bgg8), model, the Jira issue types that pick it (`issueTypes`, `defaultRunType`), and the run type the review board's "Fix N accepted findings" starts (`reviewFixRunType: fix-review`, REQ-nj7d; it needs autonomy `pull-request` and no `issueTypes`) |
| `budgets.yaml` | Night window, max runs per night, max parallel runs, whether runs that share planned files wait (`waitForSharedFiles`, REQ-bzw6), default budget per run: `maxAiCredits` (GitHub AI Credits, 1 AIC = USD 0.01, ADR-2ksp), optional `maxTokens` (the only spend limit of Claude runs), `timeoutMinutes`, `maxToolCalls` and `repeatsWithoutChange` (REQ-9p94) |
| `risk-zones.yaml` | Path globs → review tier (`high`, `medium`, `low`) |
| `sub-issues.yaml` | Optional. The sub-issues a plan's approval writes to the tracker (REQ-034 AC16, ADR-d6mj): `from: plan-tasks` (default), `rules` or `none`, and `minTasks` (default 2), the fewest tasks a plan needs to get them |
| `planning-tools.yaml` | Optional. The tools of the planning agent (REQ-034 AC17, ADR-zw5m): `allowedTools` (`read`, `shell(<command>)`; default `read`, never `write` or a bare `shell`, ADR-34y8) and `deniedTools`. E.g. `allowedTools: [read, "shell(dotnet build)"]` lets it build the code while it researches |
| `prompts/<run type>/vN.md` | Versioned run prompt templates |
| `skills/` | Skill files copied into a run's bundle |
| `refinement/` | Refinement agent instructions and the spec template (milestone 5) |
| `planning/` | Planning agent prompts of Station 2 (REQ-034): `research.md`, `plan.md`, `split.md` |
| `review/` | Reviewer instructions and review skills (milestone 7), and `fix-critics.md`, the prompt of the critic rounds before the pull request (REQ-mj26) |

Every prompt template needs the sections `## Goal`, `## Constraints`,
`## Definition of done` and `## When blocked`. Placeholders:

| Placeholder | Value |
| --- | --- |
| `{{ticket.key}}` | e.g. `ACME-101` |
| `{{ticket.summary}}` | ticket summary, as untrusted data |
| `{{spec}}` | the approved spec, as untrusted data; its examples are the visible feature files in the bundle's `features/` (REQ-038) |
| `{{plan}}` | the approved plan of the ticket (REQ-034), as untrusted data; empty for a run without one |
| `{{impactFiles}}` | files from the impact analysis, as untrusted data |
| `{{definitionOfDone}}` | the run type's test command and `definitionOfDone` items |
| `{{testCommand}}`, `{{runType}}`, `{{promptVersion}}` | from the run type |
| `{{runTypes}}` | every run type of `run-types.yaml` as `- name: description` lines (REQ-028) |
| `{{acceptanceFiles}}` | the paths the factory writes and that grade the run: the feature files the pull request carries and the stored step definitions, one `- path` per line (REQ-nj7d AC11, REQ-qj87 AC9, AC24; used by `fix-review` v2 and `implement-ticket` v4); folders end in `/` |
| `{{runHistory}}` | the factory's last finished runs, one line each, as untrusted data (REQ-029) |
