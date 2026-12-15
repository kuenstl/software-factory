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
      Hooks = new SessionHookOptions
      {
        Handlers = new SessionHooks
        {
          OnPreToolUse = (input, _) => Task.FromResult(PreToolUse(input, host)),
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
  /// The pre-tool hook: records the tool start for the trajectory and makes no permission decision, so the
  /// permission request alone decides through the tool policy. A hook that answers <c>"ask"</c> makes the
  /// runtime send a <c>PermissionRequestHook</c> confirmation, which the policy denies as an unknown kind:
  /// every tool call failed that way after the SDK 2.x upgrade (REQ-014 AC20).
  /// </summary>
  internal static PreToolUseHookOutput? PreToolUse(PreToolUseHookInput input, IAgentHost host)
  {
    host.Record("tool-start", input.ToolName);
    return null;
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
