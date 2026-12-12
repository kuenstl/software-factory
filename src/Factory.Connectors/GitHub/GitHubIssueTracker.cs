using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>
/// The issues of one GitHub repository as the factory's tickets (REQ-039, ADR-0055), over the REST API
/// (endpoints in docs/api-notes/github.md). A ticket's key is <c>&lt;prefix&gt;-&lt;number&gt;</c>, e.g. <c>WEBSHOP-42</c>
/// (<see cref="KeyPrefix"/>), so keys look and sort like Jira's everywhere else. Pull requests, which
/// GitHub lists as issues too, are left out. A sub-issue is read as a <c>Sub-task</c> of its parent, and
/// a sub-task is created as a sub-issue (<c>parent_issue_id</c>). The type is the issue's GitHub issue
/// type, else <c>Bug</c> for a <c>bug</c> label, else empty (the default run type). The token is the
/// orchestrator's GitHub token (<see cref="BearerTokenHandler"/>).
/// </summary>
public sealed partial class GitHubIssueTracker(HttpClient http, GitHubOptions options, RepositoryRef repository) : IIssueTracker
{
  public const string SystemName = "GitHub Issues";

  /// <summary>The <see cref="Issue.IssueType"/> of a sub-issue; the ticket sync leaves those out.</summary>
  public const string SubTaskType = "Sub-task";

  /// <summary>The key prefix: <see cref="GitHubOptions.IssueKeyPrefix"/>, else the repository name in capitals without other characters.</summary>
  public string KeyPrefix { get; } = PrefixFor(options.IssueKeyPrefix, repository.Slug);

  /// <summary>The project as <see cref="Factory.Core.FactoryOptions.TrackerProject"/> names it: <c>owner/name</c>.</summary>
  public string Project => $"{repository.ProjectKey}/{repository.Slug}";

  public static string PrefixFor(string? configured, string repositoryName)
  {
    var prefix = string.IsNullOrWhiteSpace(configured) ? NotKeyCharacters().Replace(repositoryName.ToUpperInvariant(), "") : configured.Trim();
    return prefix.Length > 0 && char.IsAsciiLetterUpper(prefix[0]) ? prefix : "GH" + prefix;
  }

  public async Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default)
  {
    if (!IsProject(projectKey))
    {
      return [];
    }

    var issues = new List<Issue>();
    for (var page = 1; ; page++)
    {
      var path = $"{GitHubRest.RepoPath(repository)}/issues?state=all&sort=created&direction=asc&per_page={options.PageSize}&page={page}";
      var entries = await RestCalls.ReadAsync<List<GitHubTrackedIssue>>(
        await RestCalls.SendAsync(http, GitHubRest.Request(options, HttpMethod.Get, path), SystemName, $"Repository {Project}", ct), SystemName, ct);
      issues.AddRange(entries.Where(e => e.PullRequest is null).Select(e => ToIssue(e, [])));
      if (entries.Count < options.PageSize)
      {
        // Created order is number order; sorted anyway, so keys come in key order as from Jira.
        return issues.OrderBy(i => NumberOf(i.Key)).ToList();
      }
    }
  }

  public async Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default)
  {
    if (NumberOf(key) is not { } number || await ReadAsync(number, ct) is not { PullRequest: null } issue)
    {
      return null;
    }

    return ToIssue(issue, await ListCommentsAsync(number, ct));
  }

  public async Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default)
  {
    var number = NumberOf(issueKey) ?? throw new KeyNotFoundException($"Issue {issueKey} does not exist");
    var request = GitHubRest.Request(options, HttpMethod.Post, $"{IssuePath(number)}/comments", new GitHubCommentRequest(body));
    var comment = await RestCalls.ReadAsync<GitHubComment>(await RestCalls.SendAsync(http, request, SystemName, $"Issue {issueKey}", ct), SystemName, ct);
    return ToComment(comment);
  }

  public async Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default)
  {
    // parent_issue_id takes the parent's id, not its number.
    var parent = (NumberOf(parentKey) is { } number ? await ReadAsync(number, ct) : null)
      ?? throw new KeyNotFoundException($"Issue {parentKey} does not exist");
    return await CreateAsync(new GitHubCreateIssue(summary, description, parent.Id), ct);
  }

  public async Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default)
  {
    if (!IsProject(projectKey))
    {
      throw new ArgumentException($"'{projectKey}' is not the issue repository {Project}", nameof(projectKey));
    }

    if (issue.IssueType is not null)
    {
      throw new ArgumentException("GitHub Issues has no issue types to choose from", nameof(issue));
    }

    return await CreateAsync(new GitHubCreateIssue(issue.Summary, issue.Description, null), ct);
  }

  /// <summary>None: a new issue gets no type, and its run type is the default (REQ-jby9 AC4).</summary>
  public IReadOnlyList<string> FeatureIssueTypes => [];

  /// <summary>None: GitHub issues are open or closed, and the factory moves nothing (REQ-jby9, out of scope).</summary>
  public string? StatusFor(WorkflowStep workflowStep) => null;

  public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default) =>
    throw new NotSupportedException("GitHub Issues has no workflow the factory moves issues in");

  /// <summary>The issue number of <paramref name="key"/>, or null when the key is not one of this repository's.</summary>
  public int? NumberOf(string key) =>
    key.StartsWith(KeyPrefix + "-", StringComparison.Ordinal)
      && int.TryParse(key.AsSpan(KeyPrefix.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
      ? number
      : null;

  /// <summary>
  /// The issue's page on GitHub, <c>&lt;GitUrl&gt;/&lt;owner&gt;/&lt;name&gt;/issues/&lt;number&gt;</c>, as the REST API's
  /// <c>html_url</c> gives it (REQ-002 AC28, docs/api-notes/github.md); <c>null</c> for a key of another prefix.
  /// </summary>
  public Uri? WebUrl(string key) =>
    NumberOf(key) is { } number
      ? new Uri(options.GitUri(), $"{Uri.EscapeDataString(repository.ProjectKey)}/{Uri.EscapeDataString(repository.Slug)}/issues/{number}")
      : null;

  private bool IsProject(string projectKey) => string.Equals(projectKey, Project, StringComparison.OrdinalIgnoreCase);

  private string IssuePath(int number) => $"{GitHubRest.RepoPath(repository)}/issues/{number}";

  private async Task<GitHubTrackedIssue?> ReadAsync(int number, CancellationToken ct)
  {
    var response = await RestCalls.SendOrNullAsync(http, GitHubRest.Request(options, HttpMethod.Get, IssuePath(number)), SystemName, ct);
    return response is null ? null : await RestCalls.ReadAsync<GitHubTrackedIssue>(response, SystemName, ct);
  }

  private async Task<Issue> CreateAsync(GitHubCreateIssue body, CancellationToken ct)
  {
    var request = GitHubRest.Request(options, HttpMethod.Post, $"{GitHubRest.RepoPath(repository)}/issues", body);
    var created = await RestCalls.ReadAsync<GitHubTrackedIssue>(await RestCalls.SendAsync(http, request, SystemName, $"Repository {Project}", ct), SystemName, ct);
    return ToIssue(created, []);
  }

  private async Task<IReadOnlyList<IssueComment>> ListCommentsAsync(int number, CancellationToken ct)
  {
    var comments = new List<IssueComment>();
    for (var page = 1; ; page++)
    {
      var request = GitHubRest.Request(options, HttpMethod.Get, $"{IssuePath(number)}/comments?per_page={options.PageSize}&page={page}");
      var entries = await RestCalls.ReadAsync<List<GitHubComment>>(
        await RestCalls.SendAsync(http, request, SystemName, $"Issue {KeyPrefix}-{number}", ct), SystemName, ct);
      comments.AddRange(entries.Select(ToComment));
      if (entries.Count < options.PageSize)
      {
        return comments;
      }
    }
  }

  private Issue ToIssue(GitHubTrackedIssue issue, IReadOnlyList<IssueComment> comments)
  {
    var parent = ParentNumber(issue.ParentIssueUrl);
    return new Issue(
      $"{KeyPrefix}-{issue.Number}",
      parent is null ? TypeOf(issue) : SubTaskType,
      issue.Title,
      issue.Body ?? "",
      issue.State,
      parent is null ? null : $"{KeyPrefix}-{parent}",
      AcceptanceCriteria(issue.Body ?? "", options.AcceptanceCriteriaHeading),
      comments)
    {
      IsSubTask = parent is not null,
    };
  }

  private static string TypeOf(GitHubTrackedIssue issue)
  {
    if (!string.IsNullOrWhiteSpace(issue.Type?.Name))
    {
      return issue.Type.Name;
    }

    var labels = (issue.Labels ?? []).Select(l => l.ValueKind == JsonValueKind.String ? l.GetString()
      : l.ValueKind == JsonValueKind.Object && l.TryGetProperty("name", out var name) ? name.GetString() : null);
    return labels.Any(l => string.Equals(l, "bug", StringComparison.OrdinalIgnoreCase)) ? "Bug" : "";
  }

  // UNVERIFIED: parent_issue_url ends in /issues/{number} of the parent; the docs give only its format (uri).
  // A parent in another repository is read as no parent, as its number would name an issue of this one.
  private int? ParentNumber(string? url)
  {
    if (string.IsNullOrWhiteSpace(url))
    {
      return null;
    }

    var match = ParentUrl().Match(url);
    return match.Success
      && string.Equals(match.Groups["owner"].Value, repository.ProjectKey, StringComparison.OrdinalIgnoreCase)
      && string.Equals(match.Groups["repo"].Value, repository.Slug, StringComparison.OrdinalIgnoreCase)
      ? int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture)
      : null;
  }

  /// <summary>
  /// The acceptance criteria (REQ-039 AC4): the list items under <paramref name="heading"/> in the body, without
  /// their markers or task-list boxes. Empty when the body has no such heading.
  /// </summary>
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

  private static IssueComment ToComment(GitHubComment c) =>
    new(c.Id.ToString(CultureInfo.InvariantCulture), c.User?.Login ?? "", c.Body, c.CreatedAt);

  // A Markdown ATX heading: up to three spaces, one to six '#', the text, optional closing '#'.
  [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(?<text>.*?)\s*#*\s*$")]
  private static partial Regex Heading();

  // A list item: '-', '*', '+' or '1.' / '1)', optionally a task-list box.
  [GeneratedRegex(@"^\s*(?:[*+-]|\d+[.)])\s+(?:\[[ xX]\]\s+)?(?<text>.*)$")]
  private static partial Regex ListItem();

  [GeneratedRegex("[^A-Z0-9]")]
  private static partial Regex NotKeyCharacters();

  [GeneratedRegex(@"/repos/(?<owner>[^/]+)/(?<repo>[^/]+)/issues/(?<number>\d+)/?$")]
  private static partial Regex ParentUrl();
}
