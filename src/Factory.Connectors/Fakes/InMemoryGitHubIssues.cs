using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>In-memory GitHub issues for demo mode and tests (REQ-037). Read-only, so thread-safe.</summary>
public sealed class InMemoryGitHubIssues(IEnumerable<GitHubIssue> issues) : IGitHubIssues
{
  private readonly IReadOnlyList<GitHubIssue> _issues = issues.ToList();

  public Task<GitHubIssue?> GetIssueAsync(RepositoryRef repository, int number, CancellationToken ct = default) =>
    Task.FromResult(_issues.FirstOrDefault(i =>
      string.Equals(i.Repository.ProjectKey, repository.ProjectKey, StringComparison.OrdinalIgnoreCase)
      && string.Equals(i.Repository.Slug, repository.Slug, StringComparison.OrdinalIgnoreCase)
      && i.Number == number));
}
