// GHCP001: the SDK marks PermissionDecision as experimental (documented in its README).
#pragma warning disable GHCP001
using Factory.Core.Secrets;
using GitHub.Copilot;
using GitHub.Copilot.Rpc;

namespace Factory.Executors.Copilot;

/// <summary>
/// The only class that talks to the GitHub Copilot SDK (GitHub.Copilot.SDK 1.0.34,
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
      Connection = options.CliPath is null ? null : RuntimeConnection.ForStdio(options.CliPath),
      GitHubToken = token,
      UseLoggedInUser = token is null,
      // Replaces the inherited environment of the runtime process and so of the agent's shell commands:
      // the orchestrator's secrets stay behind (QUAL-001; CopilotClientOptions.Environment, SDK 1.0.34).
      Environment = ChildEnvironment.Current(),
    });
    await client.StartAsync(ct);

    await using var session = await client.CreateSessionAsync(new SessionConfig
    {
      Model = request.Model,
      WorkingDirectory = request.WorkspacePath,
      EnableSessionStore = false,
      OnPermissionRequest = (permission, _) => Task.FromResult(Decide(permission, host)),
      Hooks = new SessionHooks
      {
        // Recorded for the trajectory; the decision itself is taken on the permission request.
        OnPreToolUse = (input, _) =>
        {
          host.Record("tool-start", input.ToolName);
          return Task.FromResult<PreToolUseHookOutput?>(new PreToolUseHookOutput { PermissionDecision = "ask" });
        },
      },
    }, ct);

    var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var subscription = session.On<SessionEvent>(evt =>
    {
      switch (evt)
      {
        case AssistantUsageEvent usage:
          // UNVERIFIED: treating Cost (the model multiplier) as premium requests used by this call.
          host.ReportUsage((long)(usage.Data.InputTokens ?? 0), (long)(usage.Data.OutputTokens ?? 0), usage.Data.Cost ?? 0);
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
