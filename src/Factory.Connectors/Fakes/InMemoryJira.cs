using System.Globalization;
using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>
/// In-memory Jira Data Center for demo mode and tests. Thread-safe: the API and the scheduler call
/// it concurrently. It has no workflow: a transition moves an issue to any status (REQ-jby9 AC6).
/// </summary>
public sealed class InMemoryJira : IIssueTracker
{
  private readonly object _gate = new();
  private readonly List<Issue> _issues;
  private readonly TimeProvider _time;
  private readonly IReadOnlyDictionary<WorkflowStep, string> _statuses;
  private int _nextCommentId = 10_001;

  /// <param name="featureIssueTypes">The types a new feature can be created as, the default first; <c>Story</c> when empty.</param>
  /// <param name="statuses">The status each step moves a ticket to; none when empty.</param>
  public InMemoryJira(TimeProvider time, IEnumerable<Issue> seed, IReadOnlyList<string>? featureIssueTypes = null, IReadOnlyDictionary<WorkflowStep, string>? statuses = null)
  {
    _time = time;
    _issues = seed.ToList();
    FeatureIssueTypes = featureIssueTypes is { Count: > 0 } types ? types : ["Story"];
    _statuses = statuses ?? new Dictionary<WorkflowStep, string>();
  }

  public IReadOnlyList<string> FeatureIssueTypes { get; }

  public string? StatusFor(WorkflowStep workflowStep) => _statuses.TryGetValue(workflowStep, out var status) ? status : null;

  public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default)
  {
    lock (_gate)
    {
      var issue = Require(issueKey);
      Replace(issue, issue with { Status = status });
      return Task.CompletedTask;
    }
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
      var comment = new IssueComment((_nextCommentId++).ToString(CultureInfo.InvariantCulture), FakeIdentity.ServiceAccount, body, _time.GetUtcNow());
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
      var subTask = new Issue($"{project}-{number}", "Sub-task", summary, description, "To Do", parent.Key, [], []) { IsSubTask = true };
      _issues.Add(subTask);
      return Task.FromResult(subTask);
    }
  }

  public Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default)
  {
    var type = issue.IssueType is null ? FeatureIssueTypes[0]
      : FeatureIssueTypes.FirstOrDefault(t => string.Equals(t, issue.IssueType.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"'{issue.IssueType}' is not one of the issue types of a new feature ({string.Join(", ", FeatureIssueTypes)})", nameof(issue));
    lock (_gate)
    {
      var numbers = _issues.Where(i => ProjectOf(i.Key) == projectKey).Select(i => NumberOf(i.Key)).ToList();
      var created = new Issue($"{projectKey}-{(numbers.Count == 0 ? 1 : numbers.Max() + 1)}", type, issue.Summary, issue.Description, "To Do", null, issue.AcceptanceCriteria.ToList(), []);
      _issues.Add(created);
      return Task.FromResult(created);
    }
  }

  private Issue Require(string key) =>
    _issues.FirstOrDefault(i => i.Key == key) ?? throw new KeyNotFoundException($"Issue {key} does not exist");

  private void Replace(Issue old, Issue updated) => _issues[_issues.IndexOf(old)] = updated;

  private static string ProjectOf(string key) => key[..key.LastIndexOf('-')];

  private static int NumberOf(string key) => int.Parse(key[(key.LastIndexOf('-') + 1)..], CultureInfo.InvariantCulture);
}
