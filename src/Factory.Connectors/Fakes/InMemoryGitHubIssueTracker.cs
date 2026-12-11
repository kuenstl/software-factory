using Factory.Connectors.GitHub;
using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>
/// In-memory GitHub Issues as the issue tracker (REQ-039), for demo mode with <c>Factory:IssueTracker=GitHub</c>
/// and tests: keys <c>&lt;prefix&gt;-&lt;number&gt;</c>, new issues <c>open</c> of type <see cref="GitHubIssueTracker.DefaultType"/>,
/// sub-tasks are sub-issues. Thread-safe; the bookkeeping is <see cref="InMemoryJira"/>'s.
/// </summary>
public sealed class InMemoryGitHubIssueTracker(TimeProvider time, IEnumerable<Issue> seed) : IIssueTracker
{
  private readonly InMemoryJira _issues = new(time, seed, GitHubIssueTracker.DefaultType, "open");

  public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default) => _issues.ListIssuesAsync(projectKey, ct);

  public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => _issues.GetIssueAsync(key, ct);

  public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) => _issues.AddCommentAsync(issueKey, body, ct);

  public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) =>
    _issues.CreateSubTaskAsync(parentKey, summary, description, ct);

  public Task<Issue> CreateIssueAsync(string projectKey, string summary, string description, CancellationToken ct = default) =>
    _issues.CreateIssueAsync(projectKey, summary, description, ct);
}
