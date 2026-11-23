# Risks and technical debt

Knowingly accepted shortcuts and open risks. Identifiers are never reused.

| ID | Risk | Mitigation now | Next step |
| --- | --- | --- | --- |
| RISK-001 | The CopilotSdkExecutor runs the agent as the orchestrator's account on the VM, without a container or sandbox. A tool that escapes the policy acts with that account's rights. | Tool policy on every permission request (ADR-0010); workspace is a fresh clone; no tokens in the process except the Copilot token. | Run the agent under a dedicated low-privilege account, or prefer the TeamCityExecutor (milestone 8) for untrusted work. |
| RISK-003 | Resolved: approval wrote sub-tasks first and the comment last, so a retry after a Jira failure created the sub-tasks again. | Each sub-task key and the comment id are saved as they are written; a retry skips them; the draft is locked until the approval finishes; one approval at a time. | None. |
| RISK-002 | The tool policy only sees what the Copilot runtime asks permission for. Whether every built-in tool that touches files or the shell asks is not verified. | Deny by default for every kind it does see; trajectory records tool starts from `OnPreToolUse`. | Verify with a logged-in run (docs/copilot-executor.md); then restrict `AvailableTools` to the verified tool names. |
| RISK-004 | Verification builds and runs the agent's patch, including the tests it wrote, as the orchestrator's account on the orchestrator machine (REQ-013). Malicious code in a patch runs with that account's rights. | The patch guard runs first; the checkout is a fresh clone in the data folder; no tokens are in the verification process's arguments or files. | Run verification under a dedicated low-privilege account or in a container, or move it to a TeamCity build (milestone 8). |
| RISK-005 | Resolved: the source mirror existed only for demo mode. | Production mode keeps a clone of the Bitbucket repository at `Factory:SourceRepository` up to date with the orchestrator's token (`GitSourceMirror`; the token is never stored in the mirror). | None. |
