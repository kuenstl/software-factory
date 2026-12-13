## REQ-9p94: Tool-call budget and stall stop

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** A run stops today on its timeout, its token or premium-request budget, when it is blocked, or when the patch guard rejects it (REQ-014 AC7, AC9; REQ-012). An agent that loops, rerunning the same failing tests without changing anything, burns its budget until the timeout. A limit on tool calls bounds the loop of one session, and the same command asked for again and again with no file written in between is how a stuck agent looks from outside (workshop slide "Every loop must end on its own"). Both are counted where every tool call is decided, so they work on every runtime that asks the factory first.
- **Gherkin:** `Acceptance/Features/CopilotSdkExecutor.feature`
- **Tests:** `Executors/ToolCallBudgetTests`, `Executors/CopilotSdkExecutorTests` (tool-call budget, stall), `Configuration/FactoryConfigLoaderTests` (budget fields)
- **Implementation:** `Factory.Core/Bundles/ContextBundle.cs` (`RunBudget`), `Factory.Core/Configuration/FactoryConfigLoader.cs`, `Factory.Executors/Copilot/ToolCallBudget.cs`, `Factory.Executors/Copilot/CopilotSdkExecutor.cs` (`Host`), `factory/budgets.yaml`

### User story

As a team, I want a run to stop when its agent makes too many tool calls or keeps asking for the same command without changing a file, so that a stuck agent does not use the whole night's budget.

### Acceptance criteria

1. `maxToolCalls` in a budget (`defaultRunBudget` in `budgets.yaml`, or a run type's `budget`) is the most tool calls the agent may ask for. The next call is denied and does not run, and the run stops with status `BudgetExceeded`; the patch so far is kept and the tests are not run (REQ-014 AC7, AC8).
2. `repeatsWithoutChange` (at least 2) stops the run the same way when the agent asks for the same shell command that many times with no allowed file write in between. Commands are compared with their spaces collapsed; a denied command counts as asked for.
3. The run's summary says which limit stopped it and, for a stall, the command (`The factory stopped the agent: …`), and the trajectory's `stopped` line names it too.
4. Both limits apply to the executors that decide every tool call through the run's tool policy: the Copilot SDK executor and the Claude executor on the API or the CLI (REQ-014 AC6, AC16, AC18). Without the fields there is no such limit, as before.

### Business rules

- A run type's budget overrides the defaults field by field, as for the other budget fields (REQ-010 business rule).
- Only a write the policy allows resets the repeat count; reading files does not.

### Out of scope

- The build-agent executor: the Copilot CLI on TeamCity or GitHub Actions decides its tools itself from `--allow-tool` and `--deny-tool`, and the factory sees no single call there.
- A loop per task with three failures per task: a run implements the whole approved plan in one session (REQ-034 out of scope).

### Open questions

- None.
