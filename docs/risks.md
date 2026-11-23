# Risks and technical debt

Knowingly accepted shortcuts and open risks. Identifiers are never reused.

| ID | Risk | Mitigation now | Next step |
| --- | --- | --- | --- |
| RISK-001 | The CopilotSdkExecutor runs the agent as the orchestrator's account on the VM, without a container or sandbox. A tool that escapes the policy acts with that account's rights. | Tool policy on every permission request (ADR-0010); workspace is a fresh clone; no tokens in the process except the Copilot token. | Run the agent under a dedicated low-privilege account, or prefer the TeamCityExecutor (milestone 8) for untrusted work. |
| RISK-003 | Approval writes sub-tasks first and the comment last. If a Jira write fails midway, the created sub-tasks stay and the refinement stays a draft; approving again creates them again. | Every write and every failure is in the audit log; the draft is not lost. | Remember created sub-task keys on the refinement and skip them on the next approval. |
| RISK-002 | The tool policy only sees what the Copilot runtime asks permission for. Whether every built-in tool that touches files or the shell asks is not verified. | Deny by default for every kind it does see; trajectory records tool starts from `OnPreToolUse`. | Verify with a logged-in run (docs/copilot-executor.md); then restrict `AvailableTools` to the verified tool names. |
