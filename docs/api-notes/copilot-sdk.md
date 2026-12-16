# GitHub Copilot SDK (milestone 4)

Package `Microsoft.Copilot.SDK` **2.0.12** (formerly `GitHub.Copilot.SDK`, 1.x) (MIT, nuget.org, project
https://github.com/github/copilot-sdk), net10.0 build, which drives the
**Copilot CLI runtime 1.0.125** over JSON-RPC (stdio). Verified from the
package's README and its XML API documentation, by compiling
`CopilotSdkRuntime` against it, and by one live run here (below).

| Used in `CopilotSdkRuntime` | What the package documents |
| --- | --- |
| `new CopilotClient(new CopilotClientOptions { Mode, Runtime, GitHub })`, `StartAsync()` | `Mode = CopilotClientMode.CodingAgent` keeps the CLI-like behaviour (`Empty` would need an explicit tool list and stores logins outside the keychain, breaking `copilot /login`). `Runtime = RuntimeConnection.ForSpawnedStdio(path, environment)` spawns a given CLI; a `null` path uses the bundled runtime. `GitHub = new ClientGitHubOptions { Token, UseLoggedInUser }`: the token takes priority; `UseLoggedInUser` uses stored OAuth or `gh` auth. |
| `CreateSessionAsync(new CreateSessionOptions { Model, WorkingDirectory, State, Permissions, Hooks })` | `Permissions.OnRequest` is "called before each tool execution (file writes, shell commands, custom tools, etc.)". `State = new SessionStateOptions { EnableCrossSessionStore = false }` replaces 1.x `EnableSessionStore = false` ("session content is not written to or read from the shared session store"). `Hooks = new SessionHookOptions { Handlers = new SessionHooks { … } }`. |
| Permission request union | `PermissionRequestShell` (`FullCommandText`, `Commands`, `PossibleUrls[].Url`, `PossiblePaths`), `PermissionRequestWrite` (`FileName`, `Diff`), `PermissionRequestRead` (`Path`), `PermissionRequestUrl` (`Url`), `PermissionRequestMcp`, and more kinds (memory, custom tool, hook, workflow, extension …), all mapped to "other" and denied. |
| `PermissionDecision.ApproveOnce()` / `.Reject(reason)` (`Microsoft.Copilot.Rpc`, experimental `GHCP001`) | "Deny the request, optionally forwarding feedback to the LLM". |
| `SessionHooks.OnPreToolUse` → `PreToolUseHookOutput { PermissionDecision = "ask" }` | `"allow"`, `"deny"` or `"ask"` ("fall through to the normal permission" flow); the factory's hook returns `null` (no output, so no decision) and only records tool starts. Answering `"ask"` is not a plain fall-through on CLI 1.0.125: the runtime sends a `PermissionRequestHook` ("Hook confirmation permission request", with `ToolName`, `ToolArgs`, `HookMessage`), which the policy denies as "other", so every tool call was refused (REQ-014 AC20, 2026-12-15). |
| `PreToolUseHookOutput { PermissionDecision = "deny", PermissionDecisionReason }` (REQ-014 AC21, ADR-34y8) | `"deny"` — "block the tool from executing"; the reason is "human-readable reason for the permission decision". The factory's hook answers it only for a known built-in tool of a kind the run's policy cannot allow (`AgentRequest.Kinds`) and for `web_fetch` / `web_search`; any other tool still gets `null`. `PreToolUseHookInput.ToolName` is the "name of the tool about to be executed". |
| `CreateSessionOptions.Tools = new SessionToolOptions { ExcludedTools = new ToolSet().AddMcp("*").AddBuiltIn(name) }` (ADR-34y8) | `ExcludedTools`: "List of tool names to exclude from the session." `ToolSet` is the "builder for AvailableTools / ExcludedTools using source-qualified filter patterns (`builtin:*`, `mcp:<name>`, `custom:*`)"; it inherits from `List<string>`. `AddBuiltIn(name)`: "a specific built-in tool name (e.g. `"bash"`)"; `AddMcp("*")` matches "all MCP tools from any server". `AvailableTools` (an allowlist) is not used: a wrong built-in name there would take a needed tool away. |
| `session.On<SessionEvent>`: `AssistantUsageEvent` (`Data.InputTokens`, `Data.OutputTokens`, `Data.CopilotUsage.TotalNanoAiu`), `AssistantMessageEvent` (`Data.Content`), `SessionErrorEvent` (`Data.ErrorType`, `Data.Message`), `SessionIdleEvent` | Event types listed in the README; usage fields in the XML docs. |
| `SendAsync(new MessageOptions { Prompt })`, `AbortAsync()` | "Abort the currently processing message in this session." |
| `RuntimeConnection.ForSpawnedStdio(environment: ChildEnvironment.Current())` (ADR-0017) | The environment replaces the inherited environment of the spawned runtime process and so of the agent's shell commands: the orchestrator's secrets stay behind (QUAL-001). Compiles with a `Dictionary<string, string>`. |

Build: the package's MSBuild targets download the CLI runtime from
`github.com/github/copilot-cli/releases` and verify it against the release's
`SHA256SUMS.txt`. The factory sets `CopilotSkipCliDownload=true` by default so
builds and tests stay offline; `-p:CopilotSkipCliDownload=false` bundles the
runtime, or `Factory:Executors:CopilotSdk:CliPath` points at an installed CLI.

Live run with SDK 1.0.34 (2026-11-20, `tools/Factory.CopilotCheck spike`,
runtime downloaded): client start, session creation with this configuration,
`SendAsync` and the error event all worked; the session failed only on
authentication: `SessionErrorEvent` with `ErrorType = "query"`, message
"Execution failed: InvalidArg, No GitHub OAuth token or Copilot HMAC key
provided". A run with a Copilot login is the manual check in
[copilot-executor.md](copilot-executor.md).

Upgrade to SDK 2.0.12 (2026-12-12): the SDK and the CLI must keep matching (1.x speaks protocol 3, CLI 1.0.113 and later speak
protocol 4; SDK 2.0.12 is built for CLI 1.0.125). `tools/Factory.CopilotCheck spike` against
`@github/copilot` 1.0.125 connects and stops only at "authentication: This session is not signed in."

UNVERIFIED (need a logged-in run, and a Windows `copilot.cmd` run):
- that every built-in tool that touches files or the shell raises a permission request (tools that do not are not covered by the policy);
- that `Data.CopilotUsage` is filled on every billed call of a signed-in run (a call without it counts as zero AI Credits);
- the built-in tool names (the docs name `bash`, `grep`, `str_replace_editor`, `apply_patch`; the package's strings include `powershell`, `view`, `edit`, `create`, `web_fetch`); the factory's pre-tool hook and `ExcludedTools` use them (`CopilotSdkRuntime.BuiltInTools`, REQ-014 AC21) only to deny more: a wrong name leaves the decision to the permission request;
- that the runtime accepts an `ExcludedTools` entry that names no registered tool (the SDK only refuses a bare `*`);
- that the runtime passes its (replaced) environment on to the agent's shell commands unchanged.

## AI Credits (ADR-2ksp)

Checked 2026-12-13 in the XML docs of `Microsoft.Copilot.SDK` 2.0.12 (`lib/net10.0/Microsoft.Copilot.SDK.xml`) and on docs.github.com:

| Item | Source says |
| --- | --- |
| `AssistantUsageData.CopilotUsage` (`AssistantUsageCopilotUsage`) | "Per-request cost and usage data from the CAPI copilot_usage response field." |
| `AssistantUsageCopilotUsage.TotalNanoAiu` | "Total cost in nano-AI units for this request." |
| nano-AIU to AI Credits | "Prices are quoted in nano-AIU; divide by 1,000,000,000 to get AI Credits." |
| `AssistantUsageData.AiCreditsStatus` | "Availability of this call's reported AI-credit amount. Missing billing is unavailable, not a zero charge." |
| `AssistantUsageData.Cost` | "Model multiplier cost for billing purposes" (the legacy premium-request multiplier; no longer used). |
| [Copilot billing](https://docs.github.com/en/copilot/concepts/billing-and-usage/individuals/billing) | "Copilot usage is measured in AI credits." |
| [Models and pricing](https://docs.github.com/en/copilot/reference/copilot-billing/models-and-pricing) | Each token is priced by model, per 1 million tokens; 1 AI credit = USD 0.01. |
| [Legacy premium requests](https://docs.github.com/en/copilot/concepts/billing/copilot-requests) | Applies only to Pro and Pro+ annual plans that stayed on premium-request billing after June 1, 2026. |

## Copilot SDK token (RISK-008)

GitHub's Copilot SDK documentation says the explicit `GitHub.Token` "is passed to the CLI server via
environment variable" (Java client reference). **UNVERIFIED** for Microsoft.Copilot.SDK 2.0.12: whether
the CLI then hides it from the agent's shell commands, and whether `RuntimeConnection.ForSpawnedStdio` takes
extra CLI arguments such as `--secret-env-vars` (the GitHub docs README could not be fetched here).
