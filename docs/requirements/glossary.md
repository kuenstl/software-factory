# Glossary

| Term | Meaning |
| --- | --- |
| Orchestrator | `Factory.Web`: the only component that holds Jira, Bitbucket and TeamCity tokens, plans runs, checks patches and pushes. |
| Executor | Runs an agent on a context bundle and returns an execution result (`IExecutor`). Never holds tokens, never pushes. |
| Context bundle | The single input of an executor: `task.md`, `spec.md`, `prompt.md`, `impact-files.txt`, `run.json`, `skills/`. |
| Hidden scenarios | Holdout set of Gherkin scenarios per ticket. Stored only in the orchestrator; used to score a run afterwards. |
| Run | One execution of one run type with one prompt version for one ticket. |
| Run type | Entry of `factory/run-types.yaml`: prompt, allowed tools, protected paths, budgets (e.g. `implement-ticket`). |
| Night | The window in which planned runs start; groups runs in the morning report. |
| Patch guard | Checks a patch before anything is pushed (protected paths, weakened tests, size). |
| Scenario score | Hidden scenarios passed / total for one run. |
| Grilling | The refinement agent asks clarifying questions before it writes a spec. |
| Factory configuration | The `factory/` folder: prompts, refinement and review instructions, risk zones, run types, budgets. |
| Demo mode | Every external system is an in-memory fake, the executor is the FakeExecutor, a fixed dev user is signed in. |
| Fake | In-memory implementation of a connector port, used in demo mode and tests. |
| Risk tier | `high`, `medium`, `low` per hunk; a zone from `risk-zones.yaml` beats the AI's classification. |
