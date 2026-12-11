# API notes

What was verified about each external API, where, and when. Code that relies
on anything not confirmed here is marked `// UNVERIFIED:` (AGENTS.md rule 2).
Verified on 2026-11-19 by reading the vendors' published documentation; no
customer system was reachable, so nothing here was tried against a live server.

One file per system or package under [api-notes/](api-notes/), each with its own sources.
Add a new file for a new API instead of appending to an existing one: two branches then
do not edit the same lines. The list below is generated from the files' headings
(`node tools/docs/docs.mjs generate`, ADR-0061).

<!-- BEGIN generated: apiNotes (node tools/docs/docs.mjs generate) -->
| Notes | File |
| --- | --- |
| Anthropic C# SDK (Claude executor, ADR-0039) | [anthropic-sdk.md](api-notes/anthropic-sdk.md) |
| ASP.NET Core hosting of the web UI (ADR-0028) | [aspnet-web-ui-hosting.md](api-notes/aspnet-web-ui-hosting.md) |
| Bitbucket Data Center — REST API 1.0 (`/rest/api/latest`, `BitbucketClient`) | [bitbucket.md](api-notes/bitbucket.md) |
| Claude CLI and Copilot CLI detection (ADR-0059, ADR-0060) | [claude-cli.md](api-notes/claude-cli.md) |
| Common behaviour (all clients) | [common-behaviour.md](api-notes/common-behaviour.md) |
| Copilot CLI (milestone 8, BuildAgentExecutor) | [copilot-cli.md](api-notes/copilot-cli.md) |
| GitHub Copilot SDK (milestone 4) | [copilot-sdk.md](api-notes/copilot-sdk.md) |
| coverlet.collector (coverage gate, ADR-0029) | [coverlet.md](api-notes/coverlet.md) |
| Git isolation (ADR-0018) | [git-isolation.md](api-notes/git-isolation.md) |
| GitHub Actions — REST API (`GitHubActionsClient`, REQ-033) | [github-actions.md](api-notes/github-actions.md) |
| GitHub — REST API (`GitHubClient`, REQ-032) | [github.md](api-notes/github.md) |
| Jira Data Center — REST API 2 (`JiraClient`) | [jira.md](api-notes/jira.md) |
| PDF and Word text (REQ-037, ADR-0046) | [pdf-and-word-text.md](api-notes/pdf-and-word-text.md) |
| Server hosting on Windows (REQ-018, ADR-0037) | [server-hosting-windows.md](api-notes/server-hosting-windows.md) |
| Server-Sent Events (REQ-030, ADR-0032) | [server-sent-events.md](api-notes/server-sent-events.md) |
| Tauri 2 (desktop app, REQ-017, ADR-0038) | [tauri.md](api-notes/tauri.md) |
| TeamCity — REST API (`/app/rest`, JSON, `TeamCityClient`) | [teamcity.md](api-notes/teamcity.md) |
| YamlDotNet (milestone 3) | [yamldotnet.md](api-notes/yamldotnet.md) |
<!-- END generated: apiNotes -->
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

## Anthropic C# SDK (Claude executor, ADR-0039)

Package `Anthropic` **13.19.0** (Apache-2.0, nuget.org, repository
https://github.com/anthropics/anthropic-sdk-csharp), net9.0 build used by the
net10.0 projects. Verified from the package's XML API documentation, the Claude API
reference for C#, by compiling `ClaudeRuntime` against it, and by its tests, which
send real SDK requests to a recorded `HttpMessageHandler` (`RecordedClaude`).

| Used in `ClaudeRuntime` | What the package documents |
| --- | --- |
| `new AnthropicClient { ApiKey, HttpClient, BaseUrl }` (`Anthropic.Core.ClientOptions`) | `ApiKey` is "sent as `Authorization: Bearer`" (confirmed by the tests; not `x-api-key`). "The one you pass is used and no credential is read from the environment": with the stored key set, the SDK's own lookup (`ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN`, an `ant auth login` profile) never applies. |
| `client.Beta.Messages.Create(MessageCreateParams, CancellationToken)` (`Anthropic.Models.Beta.Messages`) | The beta endpoint, needed for `Fallbacks`; returns `BetaMessage` (`Content`, `StopReason`, `StopDetails`, `Usage`). |
| `Fallbacks = new Default()`, `Betas = ["server-side-fallback-2026-07-01"]` | "The string `default` requests the requested model's server-defined default fallback configuration. On a model that doesn't support fallbacks, the request runs on the requested model alone." |
| `CacheControl = new BetaCacheControlEphemeral()` | Top-level automatic prompt caching (wire `cache_control: {type: "ephemeral"}`). |
| `OutputConfig = new BetaOutputConfig { Effort = Effort.High }` | `output_config.effort`: `low`, `medium`, `high`, `xhigh`, `max`. |
| `BetaTool { Name, Description, InputSchema = { Properties, Required } }` in `Tools` | Client tools with a JSON schema; `InputSchema.Type` is set to `object` by the SDK. |
| `BetaContentBlock.TryPickText`, `TryPickToolUse` → `BetaToolUseBlock { ID, Name, Input }` | `Input` is `IReadOnlyDictionary<string, JsonElement>`; the model's values are read only when they have the expected JSON type. |
| `new BetaContentBlockParam(block.Json)` | The documented way to send a response block back unchanged (keeps thinking and fallback blocks). |
| `BetaToolResultBlockParam { ToolUseID, Content, IsError }` | One result for every `tool_use` block, all in one user message. |
| `BetaUsage.InputTokens`, `OutputTokens`, `CacheCreationInputTokens`, `CacheReadInputTokens` | `InputTokens` excludes the cached part. The budget counts input, cache-write and output tokens; cache reads are left out (ADR-0039). |
| Stop reasons `end_turn`, `tool_use`, `max_tokens`, `pause_turn`, `refusal` (with `StopDetails.Category`, `Explanation`) | `StopDetails` is set only for `refusal`. `pause_turn` comes only with server tools. Current models refuse a request that ends with an assistant message (prefill) and an assistant message without content, so the runtime sends neither. |

Model ids: `claude-opus-5-5` (default), `claude-sonnet-5-5`, `claude-haiku-5-5`; on these
models thinking is adaptive by default and a forced `tool_choice` is refused, so the
runtime sends neither.

UNVERIFIED (need a run with an API key):
- that the live API accepts this exact request (beta header, `fallbacks`, effort, caching, five tools) for each configured model;
- how many tokens a typical ACME-101 run spends, to size `Budget.MaxTokens` for Claude.

## Copilot CLI (milestone 8, BuildAgentExecutor)

**`@github/copilot` 1.0.112** (npm; the same runtime version as the SDK uses),
verified from `copilot --help`, `copilot help permissions` and
`copilot help environment`, run without a login:

| What | Verified |
| --- | --- |
| Headless run | `-p, --prompt <text>`: "Execute a prompt in non-interactive mode (exits after completion)" |
| Rules | `--allow-tool` / `--deny-tool` take `kind(argument)`: `shell(command:*?)` (dotnet, git, npm … match with their first subcommand: `shell(dotnet test)`, `shell(git push)`), `write(path?)`, `read(path?)` with globs, `url(domain-or-url?)`, `memory`, `<mcp-server>(tool?)`. "Deny rules win over every allow." Non-interactive mode denies what no rule allows. |
| Used flags | `--no-ask-user`, `--no-auto-update`, `--disable-builtin-mcps`, `--disallow-temp-dir`, `--secret-env-vars <vars>` (removed from shell and MCP environments), `--output-format json` (JSONL), `--usage-output-file <file>` (tokens per model), `--model <model>` |
| File access | "limited to the working directory and the system temp directory" (`--disallow-temp-dir` drops the temp directory) |
| Token | `COPILOT_GITHUB_TOKEN`, `GH_TOKEN`, `GITHUB_TOKEN` in that order of precedence |

The factory's tool patterns (`read`, `write`, `shell(<prefix>)`, `url`) are the
CLI's rule syntax, so they are passed as written (`CopilotCli.Arguments`);
`mcp` has no rule of its own: MCP servers are disabled instead.
**UNVERIFIED:** the JSON shape of the usage file (the help names input, output,
cache and reasoning tokens per model); `BuildAgentExecutor.UsageTokens` sums every
number whose name ends in `tokens`, except totals. Reading the prompt from stdin
is documented only with `--fleet` ("combine with -i, -p, or piped stdin"), so the
prompt stays a `-p` argument (at most 100 KiB, below Linux's 128 KiB per argument).

## TeamCity Kotlin DSL (milestone 8)

Verified from the TeamCity docs (kotlin-dsl, typed-parameters,
configuring-build-parameters, configuring-general-settings, build-failure-conditions;
2025.11): `version = "2025.11"`, `project { buildType(X) }`,
`object X : BuildType({ id(..); name = ..; params { param(..); password(..) }; steps { script { scriptContent = .. } }; requirements { startsWith("teamcity.agent.jvm.os.name", ..) } })`,
`%parameter%` references, `env.` parameters become environment variables, artifact
rules `source => target`, and that password values are hidden "from the UI, build
logs, DSL code, and REST API response payload". The REST password parameter
(`type.rawValue = "password"`) is from the start-and-cancel-builds and
typed-parameters pages.
`vcs { cleanCheckout = true }` is verified from the DSL reference (VcsSettings: "If true, all files in
build's working directory will be deleted before the build is started"; ADR-0018).
**UNVERIFIED** (the DSL API reference did not load): `vcs { root(DslContext.settingsRoot) }`,
`artifactRules`, `failureConditions { executionTimeoutMin }`, and a `password`
parameter with an empty default. They are on the checklist in `docs/teamcity.md`.

## Jira PAT expiry (for milestone 9)

The PAT page documents `/rest/pat/latest/tokens` for creating and listing tokens; the health page's expiry warning can build on it. Not yet checked in detail.

## Git isolation (ADR-0018)

Every git the factory starts runs with `GIT_CONFIG_GLOBAL=/dev/null` (`NUL` on Windows),
`GIT_CONFIG_NOSYSTEM=1`, `GIT_TERMINAL_PROMPT=0`, `-c core.hooksPath=/dev/null`,
`-c core.fsmonitor=false` and `--no-replace-objects`, and without inherited `GIT_CONFIG_*`,
`GIT_DIR`, `GIT_WORK_TREE` and similar variables (git-config(1) "ENVIRONMENT", git(1)).
`GIT_CONFIG_GLOBAL` and `GIT_CONFIG_NOSYSTEM` replace the global and system files; they need
git 2.32 (RISK-009). Pushes add `-c http.followRedirects=false`, `-c protocol.allow=never`,
`-c protocol.https.allow=always`, `-c protocol.file.allow=always` and the header as
`http.<remote>.extraHeader` (git-config(1) `http.<url>.*`, `protocol.<name>.allow`), and
`--no-verify` on commit and push.

## Copilot SDK token (RISK-008)

GitHub's Copilot SDK documentation says the explicit `GitHubToken` "is passed to the CLI server via
environment variable" (Java client reference). **UNVERIFIED** for GitHub.Copilot.SDK 1.0.34: whether
the CLI then hides it from the agent's shell commands, and whether `RuntimeConnection.ForStdio` takes
extra CLI arguments such as `--secret-env-vars` (the GitHub docs README could not be fetched here).

## Server-Sent Events (REQ-030, ADR-0032)

Checked against the ASP.NET Core 10 reference assemblies installed with the SDK
(`Microsoft.AspNetCore.App.Ref` 10.0.x, `Microsoft.AspNetCore.Http.Results.xml`) and compiled with
warnings as errors: `TypedResults.ServerSentEvents<T>(IAsyncEnumerable<SseItem<T>>)` writes
`text/event-stream`, one event per item with `SseItem<T>.EventType` as `event:`; a `string` data is
written as is, not as JSON. `System.Net.ServerSentEvents.SseItem<T>` and `SseParser.Create(stream)`
come with .NET 10 (`System.Net.ServerSentEvents.xml`); the acceptance steps read the stream with the
parser. EF Core's `SaveChangesInterceptor` (`SavingChanges[Async]`, `SavedChanges[Async]`,
`SaveChangesFailed[Async]`, `SaveChangesCanceled[Async]`) is registered with
`DbContextOptionsBuilder.AddInterceptors`; tried in `Web/ChangeFeedInterceptorTests`.

The UI reads the stream with `fetch` and `ReadableStream.getReader()` (WHATWG Streams, in every
supported browser and Node 22), not `EventSource`, which cannot send an `Authorization` header.

## Server hosting on Windows (REQ-018, ADR-0037)

Checked on 2026-12-09 against the XML documentation in the packages and reference assemblies,
because learn.microsoft.com was not reachable from the build environment; compiled with
warnings as errors and, where Linux allows, tried in `Web/ServerHostingTests`.

| Call | Source | Notes |
| --- | --- | --- |
| `AuthenticationBuilder.AddNegotiate()` | `Microsoft.AspNetCore.Authentication.Negotiate` 10.0.15 | "Negotiate (also known as Windows, Kerberos, or NTLM) authentication"; `EnableLdap` "should only be used on Linux". Tried: the handler answers every request itself and throws `NotSupportedException` without Kestrel's `IConnectionItemsFeature`, so TestServer tests remove the scheme. |
| `IServiceCollection.AddWindowsService(Action<WindowsServiceLifetimeOptions>)`, `WindowsServiceHelpers.IsWindowsService()` | `Microsoft.Extensions.Hosting.WindowsServices` 10.0.15 | "context aware and will only activate if it detects the process is running as a Windows Service"; it does not set the content root, so `Program.cs` sets it to `AppContext.BaseDirectory` for a service. |
| `KestrelServerOptions.ListenAnyIP(int, Action<ListenOptions>)`, `ListenOptions.UseHttps(X509Certificate2)`, `HttpProtocols.Http1` | `Microsoft.AspNetCore.Server.Kestrel.Core.xml` (App.Ref 10.0.15) | Tried with a self-signed certificate: HTTPS answers, plain HTTP on the same port does not. |
| `AuthorizationPolicyBuilder.RequireRole(params string[])` | `Microsoft.AspNetCore.Authorization.xml` | with `WindowsPrincipal.IsInRole(string)`: "belongs to the Windows user group with the specified name" (`System.Security.Principal.Windows.xml`). |
| `IDataProtectionBuilder.ProtectKeysWithDpapiNG(string, DpapiNGProtectionDescriptorFlags)` | `Microsoft.AspNetCore.DataProtection.xml` | Windows 8 / Server 2012 and later; the parameterless overload protects for "the current Windows user account". |
| `X509Store`, `X509Certificate2Collection.Find(FindByThumbprint, …)` | .NET 10 BCL | tried in `CurrentUser\My` on Linux. |

**UNVERIFIED** (to be tried on a Windows Server in a domain, see `docs/setup-windows-server.md`):
- that Negotiate does not work over HTTP/2, the reason the endpoint offers HTTP/1.1 only;
- the `SID=… OR SID=…` syntax of DPAPI-NG protection descriptors;
- `sc.exe config <service> obj= <domain>\<gmsa>$` without `password=` for a gMSA, and that it grants "Log on as a service";
- `sc.exe failure <service> reset= … actions= restart/60000/…`;
- `New-Service`, `New-NetFirewallRule`/`Remove-NetFirewallRule -DisplayName`, `icacls … /inheritance:r /grant:r *<SID>:(OI)(CI)F` as used in `deploy/windows-server/install.ps1`; both scripts parse in PowerShell 7.4.

## Tauri 2 (desktop app, REQ-017, ADR-0038)

Checked on 2026-12-09 against the sources of the crates as published on crates.io
(`tauri` 2.13.0, `tauri-build` 2.8.0, `tauri-utils` 2.11.0, `tauri-plugin-single-instance` 2.5.5)
and the CLI `@tauri-apps/cli` 2.13.0 (npm); v2.tauri.app was not reachable. Built on Ubuntu 24.04
and run from the .deb under Xvfb; Windows is built and tested in CI only.

| Call or setting | Where in the source | Tried |
| --- | --- | --- |
| `TrayIconBuilder::with_id`, `.menu`, `.tooltip`, `.icon`, `.on_menu_event`, `.build`; `AppHandle::tray_by_id`, `TrayIcon::set_tooltip` | `tauri/src/tray/mod.rs`, `app.rs` (feature `tray-icon`) | compiled; no tray host in the container |
| `MenuItem::with_id(manager, id, text, enabled, accelerator)`, `set_enabled`; `Menu::with_items` | `tauri/src/menu/normal.rs`, `menu/menu.rs` | compiled |
| `WebviewWindowBuilder::new(manager, label, WebviewUrl::App(..))`, `.title`, `.inner_size`, `.build`; `WebviewWindow::navigate(Url)`, `url()`, `eval`, `show`, `unminimize`, `set_focus`, `close` | `tauri/src/webview/webview_window.rs` | yes: the start page, then the UI with the token |
| `RunEvent::ExitRequested { code, api }`, `ExitRequestApi::prevent_exit`; `AppHandle::exit` | `tauri/src/app.rs` ("`None` when the exit is requested by user interaction") | yes: closing the window keeps the app |
| `PathResolver::resource_dir()` | `tauri/src/path/desktop.rs` | yes: `/usr/lib/Software Factory/backend` from the .deb |
| `tauri_plugin_single_instance::init(|app, args, cwd| ..)` | `tauri-plugin-single-instance/src/lib.rs` | compiled |
| `bundle.externalBin` (`<name>-<target triple>[.exe]`, installed next to the app without the triple), `bundle.resources` (map), `bundle.targets`, `bundle.windows.nsis.installMode: "currentUser"`, `bundle.linux.deb.depends` | `tauri-utils/src/config.rs` | yes on Linux: `/usr/bin/factory-backend` next to `/usr/bin/software-factory` |
| `std::os::unix::process::CommandExt::process_group(0)`; `std::os::windows::process::CommandExt::creation_flags` with `CREATE_NEW_PROCESS_GROUP` (0x200) and `CREATE_NO_WINDOW` (0x08000000) | Rust standard library; the flag values are Win32 constants | yes on Linux: the backend outlives the app; Windows compiled for `x86_64-pc-windows-gnu` |

| App commands from a page: `Builder::invoke_handler(generate_handler![..])`, `#[tauri::command] async fn` taking `AppHandle` and `WebviewWindow` (its `label()`); `app.withGlobalTauri` exposes `window.__TAURI__.core.invoke` (first-run wizard, ADR-0054) | `tauri/src/app.rs`, `tauri-macros`, `tauri-utils/src/config.rs` (`with_global_tauri`) | yes: the wizard on Ubuntu 24.04 under Xvfb, demo to real mode |
| Without an app ACL manifest, app commands are checked only for remote origins, and a remote origin needs an explicit `remote` capability: "remote content can never reach custom commands unless an explicit `remote` capability has been configured for them" (test `remote_origin_blocked_for_custom_commands_without_app_manifest`). Local is `tauri://localhost` or `http://tauri.localhost`; the backend's `http://127.0.0.1:<port>` is remote | `tauri/src/webview/mod.rs` (`is_local_url`, the IPC handler's ACL check) | from the source and its test; the app defines no capabilities, so the backend's UI cannot call the wizard's commands |
| `WebviewWindowBuilder::initialization_script(script)` (main frame only, runs before the page's scripts on every top-level navigation, remote pages included) and `.on_navigation(|url| -> bool)` (`false` cancels the navigation) for "Switch to real mode" (ADR-0057). `AppHandle::run_on_main_thread` runs at once when called on the main thread (`tauri-runtime-wry` `send_user_message`), so the wizard opens from another thread instead | `tauri/src/webview/webview_window.rs`, `tauri-runtime-wry/src/lib.rs` | compiled; **UNVERIFIED** in a running WebKitGTK or WebView2 window |

**UNVERIFIED:** that a backend started with these flags outlives the app on Windows (CI builds
it but does not run the GUI), and the NSIS per-user install itself.

## PDF and Word text (REQ-037, ADR-0046)

Checked on 2026-12-10 against the XML documentation shipped in the NuGet packages `PdfPig` 0.1.16
and `DocumentFormat.OpenXml` 3.5.1 (with `DocumentFormat.OpenXml.Framework` 3.5.1), and tried in
`Connectors/DocumentTextTests` on files the packages' own writers build (`Support/TestDocuments`)
and, in Playwright, on a hand-written PDF.

| Call | Where | Tried |
| --- | --- | --- |
| `UglyToad.PdfPig.PdfDocument.Open(byte[], ParsingOptions?)`, `GetPages()` | `UglyToad.PdfPig.xml` | yes: page order kept |
| `ContentOrderTextExtractor.GetText(Page, bool addDoubleNewline)` (namespace `UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor`) | `UglyToad.PdfPig.DocumentLayoutAnalysis.xml` | yes |
| `PdfDocumentEncryptedException` (thrown by `Open` for a PDF that needs a password) | `UglyToad.PdfPig.xml` | not tried: the builder writes no encrypted PDF |
| `PdfDocumentBuilder.AddStandard14Font`, `AddPage(PageSize)`, `PdfPageBuilder.AddText`, `Build()` (tests only) | `UglyToad.PdfPig.xml` | yes |
| `WordprocessingDocument.Open(Stream, bool isEditable, OpenSettings)`, `OpenSettings.MaxCharactersInPart`; `MainDocumentPart.Document.Body` | `DocumentFormat.OpenXml.xml`, `DocumentFormat.OpenXml.Framework.xml` | yes |
| `Paragraph.Descendants<Text>()`: `w:t` only, so `DeletedText` (`w:delText`) of a tracked deletion is not read; table paragraphs are body descendants | `DocumentFormat.OpenXml.xml` | yes: the deletion is left out, the table cell is read |
| `OpenXmlPackageException`, `InvalidDataException` for a file that is not a Word package | — (caught as any exception) | yes: a damaged `.docx` and a zip without a Word document are refused |
