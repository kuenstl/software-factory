# GitHub Copilot SDK (milestone 4)

Package `GitHub.Copilot.SDK` **1.0.34** (MIT, nuget.org, project
https://github.com/github/copilot-sdk), net10.0 build, which drives the
**Copilot CLI runtime 1.0.112** over JSON-RPC (stdio). Verified from the
package's README and its XML API documentation, by compiling
`CopilotSdkRuntime` against it, and by one live run here (below).

| Used in `CopilotSdkRuntime` | What the package documents |
| --- | --- |
| `new CopilotClient(new CopilotClientOptions { Connection, GitHubToken, UseLoggedInUser })`, `StartAsync()` | `Connection = RuntimeConnection.ForStdio(path)` spawns a given CLI; `null` uses the bundled runtime. `GitHubToken` takes priority; `UseLoggedInUser` uses stored OAuth or `gh` auth. |
| `CreateSessionAsync(new SessionConfig { Model, WorkingDirectory, EnableSessionStore = false, OnPermissionRequest, Hooks })` | Members of `SessionConfigBase`. `OnPermissionRequest` is "called before each tool execution (file writes, shell commands, custom tools, etc.)". |
| Permission request union | `PermissionRequestShell` (`FullCommandText`, `Commands`, `PossibleUrls[].Url`, `PossiblePaths`), `PermissionRequestWrite` (`FileName`, `Diff`), `PermissionRequestRead` (`Path`), `PermissionRequestUrl` (`Url`), `PermissionRequestMcp`, and more kinds (memory, custom tool, hook, workflow, extension …), all mapped to "other" and denied. |
| `PermissionDecision.ApproveOnce()` / `.Reject(reason)` (`GitHub.Copilot.Rpc`, experimental `GHCP001`) | "Deny the request, optionally forwarding feedback to the LLM". |
| `SessionHooks.OnPreToolUse` → `PreToolUseHookOutput { PermissionDecision = "ask" }` | `"allow"`, `"deny"` or `"ask"` ("fall through to the normal permission" flow); used only to record tool starts. |
| `session.On<SessionEvent>`: `AssistantUsageEvent` (`Data.InputTokens`, `Data.OutputTokens`, `Data.Cost`), `AssistantMessageEvent` (`Data.Content`), `SessionErrorEvent` (`Data.ErrorType`, `Data.Message`), `SessionIdleEvent` | Event types listed in the README; usage fields in the XML docs. |
| `SendAsync(new MessageOptions { Prompt })`, `AbortAsync()` | "Abort the currently processing message in this session." |
| `CopilotClientOptions.Environment` (set to `ChildEnvironment.Current()`, ADR-0017) | "Gets or sets runtime environment values, replacing the inherited environment for child processes." Unsupported with `RuntimeConnection.ForInProcess()`; cannot be combined with `ChildProcessRuntimeConnection.Environment` (both throw `ArgumentException`). The default connection is stdio, a child process. Compiles with a `Dictionary<string, string>`. |

Build: the package's MSBuild targets download the CLI runtime from
`github.com/github/copilot-cli/releases` and verify it against the release's
`SHA256SUMS.txt`. The factory sets `CopilotSkipCliDownload=true` by default so
builds and tests stay offline; `-p:CopilotSkipCliDownload=false` bundles the
runtime, or `Factory:Executors:CopilotSdk:CliPath` points at an installed CLI.

Live run in this environment (2026-11-20, `tools/Factory.CopilotCheck spike`,
runtime downloaded): client start, session creation with this configuration,
`SendAsync` and the error event all worked; the session failed only on
authentication: `SessionErrorEvent` with `ErrorType = "query"`, message
"Execution failed: InvalidArg, No GitHub OAuth token or Copilot HMAC key
provided". A run with a Copilot login is the manual check in
[copilot-executor.md](copilot-executor.md).

UNVERIFIED (need a logged-in run):
- that every built-in tool that touches files or the shell raises a permission request (tools that do not are not covered by the policy);
- that `AssistantUsageData.Cost` is the premium-request multiplier the budget should count;
- the built-in tool names (the docs name `bash`, `grep`, `str_replace_editor`, `apply_patch`); the factory does not depend on them;
- that the runtime passes its (replaced) environment on to the agent's shell commands unchanged.

## Copilot SDK token (RISK-008)

GitHub's Copilot SDK documentation says the explicit `GitHubToken` "is passed to the CLI server via
environment variable" (Java client reference). **UNVERIFIED** for GitHub.Copilot.SDK 1.0.34: whether
the CLI then hides it from the agent's shell commands, and whether `RuntimeConnection.ForStdio` takes
extra CLI arguments such as `--secret-env-vars` (the GitHub docs README could not be fetched here).
