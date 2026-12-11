# Anthropic C# SDK (Claude executor, ADR-0039)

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
