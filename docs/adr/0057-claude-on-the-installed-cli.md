# ADR-0057: Claude on the installed CLI, with the login it holds

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-014 (AC18), REQ-017 (AC5.3), QUAL-001
- **Amends:** ADR-0039 (the credential: the API key stays the default runtime, the CLI is a second one)

## Context

ADR-0039 runs Claude on the Anthropic Messages API with a stored key, because there is no Claude Agent SDK
for .NET and a key the factory holds is a key the leak check guards. A developer who already uses
Claude Code is signed in on the machine; asking them for an API key is a second credential and often a
different billing. The Copilot executor already reuses the CLI's login.

## Decision

- **`ClaudeCliRuntime : IAgentRuntime`** drives the installed `claude` headless in the run's workspace:
  `-p --input-format stream-json --output-format stream-json --verbose --no-session-persistence`.
  Selected with `Factory:Executors:Claude:Runtime=Cli` (optional `CliPath`); the default stays
  `ApiKey`, so a configuration from before this ADR runs as it did, and the wizard writes `Cli`.
- **The factory still decides every tool.** The CLI runs with `--permission-mode manual
  --permission-prompt-tool stdio`: before it uses a tool it sends a `can_use_tool` request on the
  stream, the runtime maps it to a `ToolRequest` (Read/LS/Glob/Grep read; Write/Edit/MultiEdit
  write; Bash shell; everything else `Other`, which the policy denies) and answers with
  `IAgentHost.Decide`. A tool use in the output that the CLI never asked about is decided
  afterwards and a denied one ends the run: this is weaker than a decision before the call, because
  that tool already ran. `--tools` leaves out web, agent and MCP tools, `--strict-mcp-config` and
  `--disable-slash-commands` leave out extensions.
- **No project settings, no secrets.** `--setting-sources user` leaves out the repository's own
  `.claude` settings (untrusted, they could define hooks); the user's settings and login stay.
  The process environment is the orchestrator's without secrets (`ChildEnvironment`, ADR-0017),
  which also removes `ANTHROPIC_API_KEY` and `CLAUDE_CODE_OAUTH_TOKEN`: only the login of
  `claude auth login` counts. The factory stores and sees no Claude credential in this mode.
- **Usage** is the CLI's `result` event: input and cache-write tokens, output tokens, no premium requests.
- `--bare` is not used: it skips the keychain and OAuth login, which is what this mode relies on.

## Consequences

- No `anthropic-api-key` in this mode; the leak check has nothing to guard for Claude, and the
  CLI's own credential file is outside the factory's store (the agent's commands could read
  it as the same user: ADR-0018 already accepts that for the orchestrator's account).
- The stream-json events, the permission prompt protocol and `--permission-mode manual` are
  UNVERIFIED against a signed-in CLI in this repository's tests; they follow the documented Claude Code
  protocol and `claude --help` 2.1.345 and are covered by recorded lines. Try one real run
  before relying on it (docs/api-notes.md).
- The tool policy decides on the shell command text as the CLI gives it; the CLI runs it through a
  shell, so the policy's rules against chaining, pipes, redirection and substitution matter more
  here than with `ClaudeRuntime`, which runs without one.
