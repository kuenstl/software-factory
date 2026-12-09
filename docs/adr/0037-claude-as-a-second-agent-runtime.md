# ADR-0037: Claude as a second agent runtime, with a tool loop the factory owns

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** REQ-014, REQ-002, REQ-007, REQ-031, QUAL-001, QUAL-004

## Context

The orchestrator VM ran agents only through the GitHub Copilot SDK (ADR-0010). Teams
want to run the same runs, refinement chat and review on Claude. The executor, the
refinement agent and the reviewer already reach the model only through `IAgentRuntime`,
and every tool request is decided by `ToolPolicy` through `IAgentHost.Decide`.

There is no Claude Agent SDK for .NET (it exists for Python and TypeScript). The official
Anthropic C# SDK (package `Anthropic`) covers the Messages API, with client-side tools and
a beta tool runner.

## Decision

- **`ClaudeRuntime : IAgentRuntime`** in `Factory.Executors/Claude/`, the only class that
  talks to the Anthropic SDK. It runs a **manual tool loop** on the Messages API: Claude gets
  five tools the factory defines (`read_file`, `list_directory`, `write_file`, `edit_file`,
  `run_command`, in `ClaudeTools`) and no server tools (no web search, fetch or code
  execution). Every call is mapped to a `ToolRequest` and decided by the host *before* the
  runtime runs it; a denied call is answered with the policy's reason as an error result.
  The tool runner is not used: in C# a call it hands back still runs its function, so the
  policy could not be the gate.
- **Commands run without a shell.** `run_command` splits the line as a POSIX shell quotes it
  (single and double quotes, backslash escapes) and starts the program through `ProcessRunner`,
  with the orchestrator's secrets removed (`ChildEnvironment`, ADR-0017). **The policy decides on
  those words**, joined by spaces, not on the text Claude sent: otherwise `'git' push` would pass
  the policy's rule against remote git commands as the program `'git'` and then run as `git push`.
  A program path with a folder in it (`./build.sh`) is the workspace's file; without a shell,
  .NET would look for it beside the orchestrator. The policy already denies chaining, pipes,
  redirection and substitution, so nothing a shell would interpret is lost.
- **One executor class, two names.** `CopilotSdkExecutor` takes any runtime and a name:
  `copilot-sdk` on the Copilot runtime, `claude` on Claude. Both can be enabled
  (`Factory:Executors:CopilotSdk`, `Factory:Executors:Claude`); a run names the one it uses.
  The class keeps its name to keep this change small; the shared settings moved to
  `AgentOptions`.
- **Refinement chat and review use one agent:** Copilot when it is enabled, else Claude.
  Real mode needs at least one of the two (REQ-031 AC4).
- **Credential:** the secret `anthropic-api-key`, and nothing else. The runtime sets the key
  explicitly, so the SDK reads no `ANTHROPIC_API_KEY` and no `ant auth login` profile; a missing
  secret fails the session. That way the key in use is always the guarded secret the outbound
  leak check looks for (ADR-0018). Like the Copilot token, it is the only credential the
  executor holds (QUAL-001). One SDK client is kept per key, for its connections.
- **Requests:** model `claude-opus-5-5` unless the run type or the configuration names one;
  effort `high`; adaptive thinking (the model's default); top-level prompt caching, because
  every turn resends the conversation; the server-side refusal fallback
  (`fallbacks: "default"`, beta `server-side-fallback-2026-07-01`). Requests are not
  streamed, so `MaxTokens` stays at 16 000; a cut-off answer runs none of its calls and asks
  for smaller pieces, and one cut off with no content at all fails the session. `pause_turn`
  comes only with server tools, so it fails the session too rather than resending a request
  that ends with Claude's own message (a prefill, which current models refuse).
- **Budget:** Claude has no premium requests; the run's token budget and its timeout stop
  the session. The budget counts input, cache-write and output tokens of every call, not cache
  reads: every turn resends the conversation, so counting the cached prefix again on every turn
  would grow with the square of the turns and stop ordinary runs at the 400 000 tokens of
  `factory/budgets.yaml`. Cache reads cost a tenth of input tokens.

## Alternatives

- **Claude Code CLI headless (`claude -p`)** behind `IAgentRuntime`: its own tools, and the
  permission decision would go through hooks or an MCP permission tool, not through
  `ToolPolicy` in-process. Kept for the build-agent executor, should a team want it there.
- **Managed Agents:** the tools would run in Anthropic's container, not in the run's
  workspace on the orchestrator VM, and the policy could not decide them.
- **A separate `ClaudeExecutor` class:** it would duplicate workspace, patch, test and
  report handling that does not depend on the model.

## Consequences

- Runs, chat and review work on either provider with the same policy, bundle and result.
- The factory owns the agent's tools: they are simpler than Copilot's (no search tool; the
  agent lists folders and reads files), and improving them is the factory's work.
- A live Claude session needs an API key and is a manual check (docs/copilot-executor.md);
  the tests drive the real SDK over recorded answers.
- The build-agent executor (TeamCity, GitHub Actions) still runs the Copilot CLI.
