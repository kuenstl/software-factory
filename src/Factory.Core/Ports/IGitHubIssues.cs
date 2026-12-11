namespace Factory.Core.Ports;

/// <summary>
/// Extension point: reads GitHub issues as context for the refinement chat (REQ-037). Read-only;
/// the orchestrator reads with its own token. Implementations: <c>GitHubIssuesClient</c>, and
/// <c>InMemoryGitHubIssues</c> in demo mode and tests. Registered only when GitHub is configured.
/// </summary>
public interface IGitHubIssues
{
  /// <summary>The issue (a pull request is an issue too) with its comments, or <c>null</c> when it does not exist or cannot be read.</summary>
  Task<GitHubIssue?> GetIssueAsync(RepositoryRef repository, int number, CancellationToken ct = default);
}

/// <summary>The subset of a GitHub issue the factory reads. <see cref="RepositoryRef.ProjectKey"/> is the owner.</summary>
public sealed record GitHubIssue(RepositoryRef Repository, int Number, string Title, string Body, string State, IReadOnlyList<IssueComment> Comments);
