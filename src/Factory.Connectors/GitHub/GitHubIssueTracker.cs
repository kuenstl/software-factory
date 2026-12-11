using System.Text.RegularExpressions;
using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>
/// GitHub Issues of one repository as the factory's issue tracker (REQ-039, ADR-0054), over the REST API.
/// Issue <c>#42</c> is the ticket <c>&lt;prefix&gt;-42</c> (<see cref="GitHubIssueKeys"/>); the project key the
/// port speaks of is that prefix. Sub-tasks are sub-issues. Pull requests are not tickets. Every endpoint
/// is listed in docs/api-notes.md; the token is added by <see cref="BearerTokenHandler"/>.
/// </summary>
public sealed partial class GitHubIssueTracker(HttpClient http, GitHubOptions options, RepositoryRef repository) : IIssueTracker
{
  /// <summary>The issue type of a sub-issue, as Jira names sub-tasks, so the ticket sync leaves them out.</summary>
  public const string SubTaskType = "Sub-task";

  /// <summary>The issue type of an issue without one (issue types exist only in organisations that set them up).</summary>
  public const string DefaultType = "Issue";

  /// <summary>The key prefix of this repository's tickets, e.g. <c>flow</c>.</summary>
  public string Prefix { get; } = GitHubIssueKeys.Prefix(options, repository.Slug);

  private string RepoPath => GitHubRest.RepoPath(repository);

  public async Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default)
  {
    if (!string.Equals(projectKey, Prefix, StringComparison.OrdinalIgnoreCase))
    {
      return [];
    }

    var issues = new List<Issue>();
    for (var page = 1; ; page++)
    {
      var path = $"{RepoPath}/issues?state={Uri.EscapeDataString(options.IssueState)}&sort=created&direction=asc&per_page={options.PageSize}&page={page}";
      var entries = await RestCalls.ReadAsync<List<GitHubIssueDto>>(
        await RestCalls.SendAsync(http, GitHubRest.Request(options, HttpMethod.Get, path), GitHubClient.SystemName, $"Repository {repository}", ct), GitHubClient.SystemName, ct);
      issues.AddRange(entries.Where(i => !i.IsPullRequest).Select(i => ToIssue(i, [])));
      if (entries.Count < options.PageSize)
      {
        return issues.OrderBy(i => NumberOf(i.Key)).ToList();
      }
    }
  }

  public async Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default)
  {
    if (!GitHubIssueKeys.TryNumber(Prefix, key, out var number))
    {
      return null;
    }

    var issue = await ReadAsync(number, ct);
    if (issue is null)
    {
      return null;
    }

    var comments = await GitHubRest.CommentsAsync(http, options, IssuePath(number), $"Issue {key}", ct);
    return ToIssue(issue, comments);
  }

  public async Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default)
  {
    var number = RequireNumber(issueKey);
    var request = GitHubRest.Request(options, HttpMethod.Post, $"{IssuePath(number)}/comments", new GitHubNewIssueComment(body));
    var response = await RestCalls.SendAsync(http, request, GitHubClient.SystemName, $"Issue {issueKey}", ct);
    return GitHubRest.ToComment(await RestCalls.ReadAsync<GitHubComment>(response, GitHubClient.SystemName, ct));
  }

  /// <summary>Creates a sub-issue of <paramref name="parentKey"/>: the new issue names its parent by the parent's id.</summary>
  public async Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default)
  {
    var number = RequireNumber(parentKey);
    var parent = await ReadAsync(number, ct) ?? throw new KeyNotFoundException($"Issue {parentKey} does not exist");
    // UNVERIFIED: parent_issue_id takes the issue's id (not its number), as "Add sub-issue" says for sub_issue_id.
    return await CreateAsync(new GitHubNewIssue(summary, description, ParentIssueId: parent.Id), $"Issue {parentKey}", parentKey, ct);
  }

  public Task<Issue> CreateIssueAsync(string projectKey, string summary, string description, CancellationToken ct = default)
  {
    if (!string.Equals(projectKey, Prefix, StringComparison.OrdinalIgnoreCase))
    {
      throw new ArgumentException($"'{projectKey}' is not the key prefix of {repository} ('{Prefix}')", nameof(projectKey));
    }

    var type = string.IsNullOrWhiteSpace(options.FeatureIssueType) ? null : options.FeatureIssueType.Trim();
    return CreateAsync(new GitHubNewIssue(summary, description, type), $"Repository {repository}", null, ct);
  }

  /// <summary>The acceptance criteria: the list items under the configured heading of the body, without their markers.</summary>
  public static IReadOnlyList<string> AcceptanceCriteria(string body, string heading)
  {
    var criteria = new List<string>();
    var inSection = false;
    foreach (var line in body.Replace("\r\n", "\n").Split('\n'))
    {
      var title = Heading().Match(line);
      if (title.Success)
      {
        inSection = string.Equals(title.Groups["text"].Value.Trim().TrimEnd(':').Trim(), heading.Trim(), StringComparison.OrdinalIgnoreCase);
        continue;
      }

      var item = ListItem().Match(line);
      if (inSection && item.Success && item.Groups["text"].Value.Trim() is { Length: > 0 } text)
      {
        criteria.Add(text);
      }
    }

    return criteria;
  }

  private async Task<Issue> CreateAsync(GitHubNewIssue body, string what, string? parentKey, CancellationToken ct)
  {
    var response = await RestCalls.SendAsync(http, GitHubRest.Request(options, HttpMethod.Post, $"{RepoPath}/issues", body), GitHubClient.SystemName, what, ct);
    var created = await RestCalls.ReadAsync<GitHubIssueDto>(response, GitHubClient.SystemName, ct);
    // A new issue has no comments; a new sub-issue's parent is the one just given.
    var issue = ToIssue(created, []);
    return parentKey is null || issue.ParentKey is not null ? issue : issue with { IssueType = SubTaskType, ParentKey = parentKey };
  }

  private async Task<GitHubIssueDto?> ReadAsync(int number, CancellationToken ct)
  {
    var response = await RestCalls.SendOrNullAsync(http, GitHubRest.Request(options, HttpMethod.Get, IssuePath(number)), GitHubClient.SystemName, ct);
    if (response is null)
    {
      return null;
    }

    var issue = await RestCalls.ReadAsync<GitHubIssueDto>(response, GitHubClient.SystemName, ct);
    // A pull request is an issue to GitHub, but never a ticket.
    return issue.IsPullRequest ? null : issue;
  }

  private Issue ToIssue(GitHubIssueDto issue, IReadOnlyList<IssueComment> comments)
  {
    var body = issue.Body ?? "";
    var parent = ParentKey(issue.ParentIssueUrl);
    return new Issue(
      GitHubIssueKeys.Key(Prefix, issue.Number),
      issue.ParentIssueUrl is not null ? SubTaskType : issue.Type?.Name is { Length: > 0 } type ? type : DefaultType,
      issue.Title,
      body,
      issue.State,
      parent,
      AcceptanceCriteria(body, options.AcceptanceCriteriaHeading),
      comments);
  }

  /// <summary>The parent's ticket key when it is in this repository, else <c>owner/repo#n</c>.</summary>
  private string? ParentKey(string? url)
  {
    if (url is null)
    {
      return null;
    }

    // UNVERIFIED: the docs show parent_issue_url only as "string or null, format: uri"; read as …/repos/{owner}/{repo}/issues/{number}.
    var match = IssueUrl().Match(url);
    if (!match.Success)
    {
      return url;
    }

    var number = int.Parse(match.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture);
    return string.Equals(match.Groups["owner"].Value, repository.ProjectKey, StringComparison.OrdinalIgnoreCase)
      && string.Equals(match.Groups["repo"].Value, repository.Slug, StringComparison.OrdinalIgnoreCase)
        ? GitHubIssueKeys.Key(Prefix, number)
        : $"{match.Groups["owner"].Value}/{match.Groups["repo"].Value}#{number}";
  }

  private string IssuePath(int number) => $"{RepoPath}/issues/{number}";

  private int RequireNumber(string key) =>
    GitHubIssueKeys.TryNumber(Prefix, key, out var number) ? number : throw new KeyNotFoundException($"Issue {key} does not exist");

  private static int NumberOf(string key) => int.Parse(key[(key.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture);

  [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(?<text>.*?)\s*#*\s*$")]
  private static partial Regex Heading();

  // "- item", "* item", "+ item", "1. item", "1) item", task lists "- [ ] item" / "- [x] item".
  [GeneratedRegex(@"^\s*(?:[*+-]|\d+[.)])\s+(?:\[[ xX]\]\s+)?(?<text>.*)$")]
  private static partial Regex ListItem();

  [GeneratedRegex(@"/repos/(?<owner>[^/]+)/(?<repo>[^/]+)/issues/(?<number>[1-9][0-9]{0,9})/?$")]
  private static partial Regex IssueUrl();
}
