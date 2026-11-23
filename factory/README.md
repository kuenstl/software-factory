# factory/ — the team's factory configuration

Participants change the factory's behaviour here, not in code (REQ-010). The
orchestrator reads this folder for every run, validates it and stores the git
commit of this folder with every run (`-dirty` when there are uncommitted
edits). The health page shows the validation result.

| File | What it does |
| --- | --- |
| `run-types.yaml` | Run types: prompt, test command, definition of done, tools, protected paths, patch size, skills, budget |
| `budgets.yaml` | Night window, max runs per night, max parallel runs, default budget per run |
| `risk-zones.yaml` | Path globs → review tier (`high`, `medium`, `low`) |
| `prompts/<run type>/vN.md` | Versioned run prompt templates |
| `skills/` | Skill files copied into a run's bundle |
| `refinement/` | Refinement agent instructions and the spec template (milestone 5) |
| `review/` | Reviewer instructions and review skills (milestone 7) |
| `task-loop/` | Planner, implementer and task reviewer of the task loop (REQ-017); required when a run type has `taskLoop` |

Every prompt template needs the sections `## Goal`, `## Constraints`,
`## Definition of done` and `## When blocked`. Placeholders:

| Placeholder | Value |
| --- | --- |
| `{{ticket.key}}` | e.g. `ACME-101` |
| `{{ticket.summary}}` | ticket summary, as untrusted data |
| `{{spec}}` | the approved spec, as untrusted data |
| `{{impactFiles}}` | files from the impact analysis, as untrusted data |
| `{{definitionOfDone}}` | the run type's test command and `definitionOfDone` items |
| `{{testCommand}}`, `{{runType}}`, `{{promptVersion}}` | from the run type |

`task-loop/implementer.md` is the prompt of every task session of a task loop and
has the same four sections. It may also use:

| Placeholder | Value |
| --- | --- |
| `{{task.number}}`, `{{task.count}}` | the task's number and the number of tasks |
| `{{task.title}}`, `{{task.brief}}` | from the plan, as untrusted data |
| `{{findings}}` | the review findings a fix round must address, as untrusted data |
| `{{round}}`, `{{maxFixRounds}}` | the fix round (0 is the first implementation) and the run type's cap |

The task loop's instructions are adapted from the Superpowers skills
`writing-plans`, `subagent-driven-development` and `test-driven-development`
(https://github.com/obra/superpowers, MIT License, Copyright (c) 2025 Jesse Vincent).
