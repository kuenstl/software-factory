# Glossary

| Term | Meaning |
| --- | --- |
| Orchestrator | `Factory.Web`: the only component that holds Jira, Bitbucket and TeamCity tokens, plans runs, checks patches and pushes. |
| Executor | Runs an agent on a context bundle and returns an execution result (`IExecutor`). Never holds tokens, never pushes. |
| Context bundle | The single input of an executor: `task.md`, `spec.md`, `prompt.md`, `impact-files.txt`, `run.json`, `skills/`. |
| Evidence bundle | A run's sealed record, written once when it ends: its context bundle, result, verification, audit entries and a `manifest.json` of every file's SHA-256 (REQ-j3p3). For people only; no executor gets it. |
| EARS | Easy Approach to Requirements Syntax: a rule as one sentence in one of five patterns (ubiquitous, When, While, If … then, Where) with "shall" (REQ-038). |
| Hidden scenarios | Holdout set of Gherkin scenarios per ticket, chosen in the draft from the examples. Stored only in the orchestrator; used to score a run afterwards. |
| Visible scenarios | The examples not hidden, as one `.feature` file per rule. They go to the agent in the bundle's `features/` and to Jira (REQ-038). |
| Run | One execution of one run type with one prompt version for one ticket. |
| Source repository | A local git repository the orchestrator keeps in sync with Bitbucket; executors clone workspaces from it without a token. |
| Tool policy | The per-run rules that decide every tool request of an agent (ToolPolicy). |
| Run type | Entry of `factory/run-types.yaml`: prompt, allowed tools, protected paths, budgets (e.g. `implement-ticket`). |
| Night | The window in which planned runs start; it holds the limit on runs per night. |
| Patch guard | Checks a patch before anything is pushed (protected paths, weakened tests, size). |
| Scenario score | Hidden scenarios passed / total for one run. |
| Definition of Ready | What a refinement draft must have before approval: why it matters, at least one rule, an example for every rule, every open question answered. |
| Grilling | The refinement agent asks clarifying questions before it writes a spec: in rounds of numbered questions, each with a recommended answer that "yes" accepts (REQ-002 AC16). |
| Decision | A grilling question the developer answered; listed in the spec under "Decisions". |
| Open question | A grilling question left unanswered by "Move on"; it must be answered in the draft before approval. |
| Factory configuration | The `factory/` folder: prompts, refinement and review instructions, risk zones, run types, budgets, skills. |
| Configuration version | The last commit that touched `factory/`, `-dirty` with uncommitted edits; recorded in every `run.json`. |
| Untrusted data | Text from tickets, specs, PR comments or repositories, inserted into prompts and bundles only inside `<untrusted-data>` blocks. |
| Replay | Loading a stored bundle again, after checking its zip against the recorded SHA-256. |
| Demo mode | Every external system is an in-memory fake, the executor is the FakeExecutor, a fixed dev user is signed in. |
| Fake | In-memory implementation of a connector port, used in demo mode and tests. |
| Risk tier | `high`, `medium`, `low` per hunk; a zone from `risk-zones.yaml` beats the AI's classification. |
| Autonomy level | Per run type: `report` (findings only), `branch` (a verified branch) or `pull-request` (pull request and review, the default). Merging is always a person's decision. |
| Station | A step a ticket passes: refinement, planning, implementation, verification, review. Its lead time is waiting plus working. |
| Bottleneck | The station with the longest median lead time in the Station times section of the Metrics page. |
| Characterisation test | A test that pins what code does today, written before a refactoring changes it. |
