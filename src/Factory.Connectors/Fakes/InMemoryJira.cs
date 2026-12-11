using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>
/// In-memory Jira Data Center for demo mode and tests. Thread-safe: Blazor
/// Server circuits and the scheduler call it concurrently.
/// </summary>
public sealed class InMemoryJira : IIssueTracker
{
  private readonly object _gate = new();
  private readonly List<Issue> _issues;
  private readonly TimeProvider _time;
  private readonly string _featureType;
  private readonly string _newStatus;
  private int _nextCommentId = 10_001;

  /// <param name="featureType">The issue type of a created issue (Jira: <c>Story</c>).</param>
  /// <param name="newStatus">The status of a created issue or sub-task (Jira: <c>To Do</c>).</param>
  public InMemoryJira(TimeProvider time, IEnumerable<Issue> seed, string featureType = "Story", string newStatus = "To Do")
  {
    _time = time;
    _issues = seed.ToList();
    _featureType = featureType;
    _newStatus = newStatus;
  }

  public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default)
  {
    lock (_gate)
    {
      IReadOnlyList<Issue> issues = _issues
        .Where(i => ProjectOf(i.Key) == projectKey)
        .OrderBy(i => NumberOf(i.Key))
        .Select(i => i with { Comments = [] })
        .ToList();
      return Task.FromResult(issues);
    }
  }

  public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default)
  {
    lock (_gate)
    {
      return Task.FromResult(_issues.FirstOrDefault(i => i.Key == key));
    }
  }

  public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default)
  {
    lock (_gate)
    {
      var issue = Require(issueKey);
      var comment = new IssueComment((_nextCommentId++).ToString(), FakeIdentity.ServiceAccount, body, _time.GetUtcNow());
      Replace(issue, issue with { Comments = [.. issue.Comments, comment] });
      return Task.FromResult(comment);
    }
  }

  public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default)
  {
    lock (_gate)
    {
      var parent = Require(parentKey);
      var project = ProjectOf(parent.Key);
      var number = _issues.Where(i => ProjectOf(i.Key) == project).Max(i => NumberOf(i.Key)) + 1;
      var subTask = new Issue($"{project}-{number}", "Sub-task", summary, description, _newStatus, parent.Key, [], []);
      _issues.Add(subTask);
      return Task.FromResult(subTask);
    }
  }

  public Task<Issue> CreateIssueAsync(string projectKey, string summary, string description, CancellationToken ct = default)
  {
    lock (_gate)
    {
      var numbers = _issues.Where(i => ProjectOf(i.Key) == projectKey).Select(i => NumberOf(i.Key)).ToList();
      var issue = new Issue($"{projectKey}-{(numbers.Count == 0 ? 1 : numbers.Max() + 1)}", _featureType, summary, description, _newStatus, null, [], []);
      _issues.Add(issue);
      return Task.FromResult(issue);
    }
  }

  private Issue Require(string key) =>
    _issues.FirstOrDefault(i => i.Key == key) ?? throw new KeyNotFoundException($"Issue {key} does not exist");

  private void Replace(Issue old, Issue updated) => _issues[_issues.IndexOf(old)] = updated;

  private static string ProjectOf(string key) => key[..key.LastIndexOf('-')];

  private static int NumberOf(string key) => int.Parse(key[(key.LastIndexOf('-') + 1)..]);
}
