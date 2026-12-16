// GHCP001: the SDK marks PermissionDecision as experimental (documented in its README).
#pragma warning disable GHCP001, MCPSDK001
using Factory.Core.Secrets;
using Microsoft.Copilot;
using Microsoft.Copilot.Rpc;

namespace Factory.Executors.Copilot;

/// <summary>
/// The only class that talks to the GitHub Copilot SDK (Microsoft.Copilot.SDK 2.0.12,
/// verified from the package's README and XML docs; docs/api-notes/copilot-sdk.md). Every
/// permission request goes through <see cref="IAgentHost.Decide"/>; nothing is
/// approved without it.
/// </summary>
/// <remarks>
/// UNVERIFIED: a live session needs a Copilot login, so this class is checked by
/// hand (docs/copilot-executor.md) and not by the automated tests.
/// </remarks>
public sealed class CopilotSdkRuntime(CopilotSdkOptions options, ISecretProvider secrets) : IAgentRuntime
{
  public async Task RunAsync(AgentRequest request, IAgentHost host, CancellationToken ct)
  {
    var token = await TryGetTokenAsync(ct);
    await using var client = new CopilotClient(new CopilotClientOptions
    {
      Mode = CopilotClientMode.CodingAgent,
      // The environment replaces the inherited one of the runtime process and so of the agent's shell commands:
      // the orchestrator's secrets stay behind (QUAL-001; RuntimeConnection.ForSpawnedStdio, SDK 2.0.12).
      Runtime = RuntimeConnection.ForSpawnedStdio(path: options.CliPath, environment: ChildEnvironment.Current()),
      GitHub = new ClientGitHubOptions { Token = token, UseLoggedInUser = token is null },
    });
    await client.StartAsync(ct);

    await using var session = await client.CreateSessionAsync(new CreateSessionOptions
    {
      Model = request.Model,
      WorkingDirectory = request.WorkspacePath,
      // The successor of SDK 1.x EnableSessionStore = false: no write to or read from the shared session store.
      State = new SessionStateOptions { EnableCrossSessionStore = false },
      Permissions = new SessionPermissionOptions { OnRequest = (permission, _) => Task.FromResult(Decide(permission, host)) },
      // Tools of kinds the policy cannot allow are not offered at all (REQ-014 AC21, ADR-34y8).
      Tools = new SessionToolOptions { ExcludedTools = ExcludedTools(request.Kinds) },
      Hooks = new SessionHookOptions
      {
        Handlers = new SessionHooks
        {
          OnPreToolUse = (input, _) => Task.FromResult(PreToolUse(input, host, request.Kinds)),
        },
      },
    }, ct);

    var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var subscription = session.On<SessionEvent>(evt =>
    {
      switch (evt)
      {
        case AssistantUsageEvent usage:
          // The call's charge in nano-AIU; 1,000,000,000 nano-AIU are one AI Credit (docs/api-notes/copilot-sdk.md, ADR-2ksp).
          // A call without a reported amount counts as zero: the token cap and the timeout still hold.
          host.ReportUsage((long)(usage.Data.InputTokens ?? 0), (long)(usage.Data.OutputTokens ?? 0), AiCredits(usage.Data.CopilotUsage?.TotalNanoAiu));
          break;
        case AssistantMessageEvent message:
          host.Record("assistant", message.Data.Content ?? "");
          break;
        case SessionErrorEvent error:
          host.Record("error", $"{error.Data.ErrorType}: {error.Data.Message}");
          idle.TrySetException(new InvalidOperationException($"Copilot session error ({error.Data.ErrorType}): {error.Data.Message}"));
          break;
        case SessionIdleEvent:
          idle.TrySetResult();
          break;
      }
    });

    await session.SendAsync(new MessageOptions { Prompt = request.Prompt }, ct);
    try
    {
      await idle.Task.WaitAsync(ct);
    }
    catch (OperationCanceledException)
    {
      await session.AbortAsync(CancellationToken.None);
      throw;
    }
  }

  /// <summary>
  /// The built-in tools the runtime offers, by the kind of request the policy decides them as. Built-in tools of a kind
  /// a session's policy cannot allow are excluded from the session and denied by the pre-tool hook (REQ-014 AC21).
  /// </summary>
  /// <remarks>
  /// UNVERIFIED: the names. The SDK's XML docs name <c>bash</c> (<c>ToolSet.AddBuiltIn</c>); the package holds the strings
  /// <c>powershell</c>, <c>view</c>, <c>edit</c>, <c>create</c>, <c>apply_patch</c> and <c>web_fetch</c>; the rest follow
  /// the Copilot CLI docs (docs/api-notes/copilot-sdk.md). A tool not listed here falls through to the permission request.
  /// </remarks>
  internal static readonly IReadOnlyDictionary<string, ToolKind> BuiltInTools = new Dictionary<string, ToolKind>(StringComparer.OrdinalIgnoreCase)
  {
    ["bash"] = ToolKind.Shell,
    ["read_bash"] = ToolKind.Shell,
    ["write_bash"] = ToolKind.Shell,
    ["stop_bash"] = ToolKind.Shell,
    ["powershell"] = ToolKind.Shell,
    ["read_powershell"] = ToolKind.Shell,
    ["write_powershell"] = ToolKind.Shell,
    ["stop_powershell"] = ToolKind.Shell,
    ["create"] = ToolKind.Write,
    ["edit"] = ToolKind.Write,
    ["apply_patch"] = ToolKind.Write,
    ["str_replace_editor"] = ToolKind.Write,
    ["view"] = ToolKind.Read,
    ["grep"] = ToolKind.Read,
    ["glob"] = ToolKind.Read,
    ["web_fetch"] = ToolKind.Url,
    ["web_search"] = ToolKind.Url,
  };

  /// <summary>
  /// The pre-tool hook: records the tool start for the trajectory. A known built-in tool of a kind the policy cannot allow
  /// at all (<paramref name="kinds"/>; URL tools always) is denied here, so it is stopped even if the runtime would run it
  /// without a permission request (REQ-014 AC21). Any other tool gets no decision, so the permission request decides through
  /// the tool policy: a hook that answers <c>"ask"</c> makes the runtime send a <c>PermissionRequestHook</c> confirmation,
  /// which the policy denies as an unknown kind; every tool call failed that way after the SDK 2.x upgrade (REQ-014 AC20).
  /// </summary>
  /// <param name="kinds">The kinds the run's policy can allow (<see cref="ToolPolicy.Kinds"/>), or <c>null</c> for all.</param>
  internal static PreToolUseHookOutput? PreToolUse(PreToolUseHookInput input, IAgentHost host, IReadOnlySet<ToolKind>? kinds = null)
  {
    host.Record("tool-start", input.ToolName);
    if (!BuiltInTools.TryGetValue(input.ToolName ?? "", out var kind) || (kind is ToolKind.Read or ToolKind.Write or ToolKind.Shell && (kinds is null || kinds.Contains(kind))))
    {
      return null;
    }

    var reason = kind == ToolKind.Url ? "agents have no network access" : $"this session may not use {kind.ToString().ToLowerInvariant()} tools";
    host.Record("tool-denied", $"{input.ToolName}: {reason}");
    return new PreToolUseHookOutput { PermissionDecision = "deny", PermissionDecisionReason = reason };
  }

  /// <summary>
  /// The tools a session is created without: every MCP tool, the URL tools and the built-in tools of kinds the policy
  /// cannot allow (<c>SessionToolOptions.ExcludedTools</c> as a <c>ToolSet</c>, SDK 2.0.12; ADR-34y8).
  /// </summary>
  internal static ToolSet ExcludedTools(IReadOnlySet<ToolKind>? kinds)
  {
    var excluded = new ToolSet().AddMcp("*");
    foreach (var (name, kind) in BuiltInTools.OrderBy(t => t.Key, StringComparer.Ordinal))
    {
      if (kind == ToolKind.Url || (kinds is not null && !kinds.Contains(kind)))
      {
        excluded.AddBuiltIn(name);
      }
    }

    return excluded;
  }

  private static PermissionDecision Decide(PermissionRequest permission, IAgentHost host)
  {
    var decision = host.Decide(ToToolRequest(permission));
    return decision.Allowed ? PermissionDecision.ApproveOnce() : PermissionDecision.Reject(decision.Reason);
  }

  /// <summary>Maps the SDK's permission request union onto the policy's request shape.</summary>
  internal static ToolRequest ToToolRequest(PermissionRequest permission) => permission switch
  {
    PermissionRequestShell shell => new ToolRequest(ToolKind.Shell, "shell", shell.FullCommandText, Urls: shell.PossibleUrls?.Select(u => u.Url).ToList()),
    PermissionRequestWrite write => new ToolRequest(ToolKind.Write, "write", Path: write.FileName),
    PermissionRequestRead read => new ToolRequest(ToolKind.Read, "read", Path: read.Path),
    PermissionRequestUrl url => new ToolRequest(ToolKind.Url, "url", Urls: [url.Url]),
    PermissionRequestMcp => new ToolRequest(ToolKind.Mcp, "mcp"),
    _ => new ToolRequest(ToolKind.Other, permission.GetType().Name),
  };

  /// <summary>AI Credits from the SDK's nano-AIU: "divide by 1,000,000,000 to get AI Credits" (ADR-2ksp). Nothing reported is 0.</summary>
  internal static decimal AiCredits(double? nanoAiu) => nanoAiu is { } nano ? (decimal)nano / 1_000_000_000m : 0m;

  private async Task<string?> TryGetTokenAsync(CancellationToken ct)
  {
    try
    {
      return await secrets.GetSecretAsync(options.TokenSecret, ct);
    }
    catch (SecretNotFoundException)
    {
      return null; // use the logged-in user
    }
  }
}
