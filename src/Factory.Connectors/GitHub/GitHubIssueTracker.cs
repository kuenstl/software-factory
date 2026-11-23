using System.Text.RegularExpressions;
using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>
/// GitHub Issues as the factory's tickets (REQ-017 AC1, AC2): the issues of one repository that are
/// on the Projects board in a pick-up column. Keys are <c>&lt;prefix&gt;-&lt;number&gt;</c>.
/// </summary>
public sealed partial class GitHubIssueTracker(HttpClient http, GitHubOptions options) : IIssueTracker
{
  private readonly GitHubProject _board = new(http, options);

  private RepositoryRef Repo => new(options.Owner, options.Repository);

  private string Path => GitHubApi.RepoPath(Repo);

  /// <summary>The project key of the factory is ignored: the board decides which issues are tickets.</summary>
  public async Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default)
  {
    var repository = $"{options.Owner}/{options.Repository}";
    return (await _board.ItemsAsync(ct))
      .Where(i => i.Repository.Equals(repository, StringComparison.OrdinalIgnoreCase) && i.State == "OPEN")
      .Where(i => i.Column is not null && options.Project.PickUp.Contains(i.Column, StringComparer.OrdinalIgnoreCase))
      .OrderBy(i => i.Number)
      .Select(i => new Issue(KeyOf(i.Number), "Issue", i.Title, i.Body, i.Column!, null, AcceptanceCriteria(i.Body), []))
      .ToList();
  }

  public async Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default)
  {
    if (NumberOf(key) is not { } number)
    {
      return null;
    }

    var issue = await GitHubApi.SendOrNullAsync<GhIssue>(http, GitHubApi.Request(HttpMethod.Get, $"{Path}/issues/{number}"), ct);
    if (issue is null || issue.PullRequest is { ValueKind: not System.Text.Json.JsonValueKind.Null })
    {
      return null; // a pull request is not a ticket
    }

    var comments = await GitHubApi.SendAsync<List<GhComment>>(http, GitHubApi.Request(HttpMethod.Get, $"{Path}/issues/{number}/comments?per_page=100"), $"Issue {key}", ct);
    return ToIssue(issue, comments.Select(ToComment).ToList());
  }

  public async Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default)
  {
    var number = NumberOf(issueKey) ?? throw new KeyNotFoundException($"Issue {issueKey} does not exist");
    var comment = await GitHubApi.SendAsync<GhComment>(http, GitHubApi.Request(HttpMethod.Post, $"{Path}/issues/{number}/comments", new { body }), $"Issue {issueKey}", ct);
    return ToComment(comment);
  }

  /// <summary>A new issue created as a sub-issue of the ticket (<c>parent_issue_id</c>) and added to the board.</summary>
  public async Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default)
  {
    var number = NumberOf(parentKey) ?? throw new KeyNotFoundException($"Issue {parentKey} does not exist");
    var parent = await GitHubApi.SendAsync<GhIssue>(http, GitHubApi.Request(HttpMethod.Get, $"{Path}/issues/{number}"), $"Issue {parentKey}", ct);
    var created = await GitHubApi.SendAsync<GhIssue>(http, GitHubApi.Request(HttpMethod.Post, $"{Path}/issues", new { title = summary, body = description, parent_issue_id = parent.Id }), $"Issue {parentKey}", ct);
    if (options.Project.Number > 0)
    {
      var field = await _board.FieldAsync(ct);
      await _board.AddAsync(field.ProjectId, created.NodeId, ct);
    }

    return ToIssue(created, [], parentKey);
  }

  public string KeyOf(int number) => $"{options.Prefix}-{number}";

  /// <summary>The issue number of a key of this tracker, or <c>null</c>.</summary>
  public int? NumberOf(string key) =>
    key.StartsWith(options.Prefix + "-", StringComparison.OrdinalIgnoreCase) && int.TryParse(key[(options.Prefix.Length + 1)..], out var n) && n > 0 ? n : null;

  /// <summary>The bullets under a heading "Acceptance criteria" in the issue body (REQ-017 AC1).</summary>
  public static IReadOnlyList<string> AcceptanceCriteria(string body)
  {
    var criteria = new List<string>();
    var inSection = false;
    foreach (var line in body.Replace("\r", "").Split('\n').Select(l => l.Trim()))
    {
      if (line.StartsWith('#'))
      {
        inSection = CriteriaHeading().IsMatch(line);
      }
      else if (inSection && Bullet().Match(line) is { Success: true } bullet)
      {
        criteria.Add(bullet.Groups[1].Value.Trim());
      }
    }

    return criteria;
  }

  private Issue ToIssue(GhIssue issue, IReadOnlyList<IssueComment> comments, string? parentKey = null) =>
    new(KeyOf(issue.Number), parentKey is null ? "Issue" : "Sub-issue", issue.Title, issue.Body ?? "", issue.State, parentKey, AcceptanceCriteria(issue.Body ?? ""), comments);

  private static IssueComment ToComment(GhComment c) => new(c.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), c.User?.Login ?? "", c.Body ?? "", c.CreatedAt);

  [GeneratedRegex(@"^#+\s*acceptance criteria\s*$", RegexOptions.IgnoreCase)]
  private static partial Regex CriteriaHeading();

  [GeneratedRegex(@"^(?:[-*+]|\d+[.)])\s+(?:\[[ xX]\]\s+)?(.+)$")]
  private static partial Regex Bullet();
}

/// <summary>Moves tickets' cards on the Projects board (REQ-017 AC3).</summary>
public sealed class GitHubProjectBoard(HttpClient http, GitHubOptions options) : ITicketBoard
{
  private readonly GitHubProject _board = new(http, options);

  public async Task<string?> MoveAsync(string issueKey, BoardStage stage, CancellationToken ct = default)
  {
    var column = stage == BoardStage.Refined ? options.Project.Refined : options.Project.InReview;
    if (string.IsNullOrWhiteSpace(column) || options.Project.Number <= 0)
    {
      return null;
    }

    var tracker = new GitHubIssueTracker(http, options);
    var number = tracker.NumberOf(issueKey) ?? throw new KeyNotFoundException($"Issue {issueKey} does not exist");
    var field = await _board.FieldAsync(ct);
    var option = field.Options.GetValueOrDefault(column) ?? throw new InvalidOperationException($"The board has no column {column} in {options.Project.StatusField}");
    var repository = $"{options.Owner}/{options.Repository}";
    var item = (await _board.ItemsAsync(ct)).FirstOrDefault(i => i.Number == number && i.Repository.Equals(repository, StringComparison.OrdinalIgnoreCase))?.ItemId;
    if (item is null)
    {
      var issue = await GitHubApi.SendAsync<GhIssue>(http, GitHubApi.Request(HttpMethod.Get, $"{GitHubApi.RepoPath(new RepositoryRef(options.Owner, options.Repository))}/issues/{number}"), $"Issue {issueKey}", ct);
      item = await _board.AddAsync(field.ProjectId, issue.NodeId, ct);
    }

    await _board.MoveAsync(field, item, option, ct);
    return column;
  }
}
