using Factory.Core.Bundles;

namespace Factory.Core.Execution;

/// <summary>
/// Extension point: runs an agent on one context bundle.
/// </summary>
/// <remarks>
/// An executor receives only the bundle and the workspace. It never
/// receives Jira, Bitbucket or TeamCity tokens and never pushes; the
/// orchestrator checks and pushes the returned patch (QUAL-001).
/// Implementations: <c>FakeExecutor</c> (demo, tests), <c>CopilotSdkExecutor</c>
/// (milestone 4), <c>TeamCityExecutor</c> (milestone 8).
/// </remarks>
public interface IExecutor
{
  /// <summary>Stable name shown in the run planner and stored with every run.</summary>
  string Name { get; }

  Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct);
}
