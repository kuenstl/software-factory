using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.Jira;

/// <summary>
/// Jira Data Center over REST API 2 (REQ-015). Every endpoint is listed in
/// docs/api-notes/jira.md. Authenticates with a personal access token as bearer
/// token (added by <see cref="BearerTokenHandler"/>, never by this class).
/// </summary>
public sealed partial class JiraClient(HttpClient http, JiraOptions options) : IIssueTracker
{
  public const string SystemName = "Jira";

  private string Fields => string.Join(',', new[] { "summary", "description", "status", "issuetype", "parent", options.AcceptanceCriteriaField }
    .Where(f => !string.IsNullOrWhiteSpace(f)));

  public async Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default)
  {
    if (!ProjectKey().IsMatch(projectKey))
    {
      // Keeps the JQL below free of injected clauses.
      throw new ArgumentException($"'{projectKey}' is not a Jira project key", nameof(projectKey));
    }

    var jql = Uri.EscapeDataString($"project = \"{projectKey}\" ORDER BY key ASC");
    var issues = new List<Issue>();
    var startAt = 0;
    while (true)
    {
      var path = $"rest/api/2/search?jql={jql}&startAt={startAt}&maxResults={options.PageSize}&fields={Fields}";
      var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, $"Project {projectKey}", ct);
      var page = await RestCalls.ReadAsync<JiraSearchResult>(response, SystemName, ct);
      issues.AddRange(page.Issues.Select(i => ToIssue(i, [])));
      startAt += page.Issues.Count;
      if (page.Issues.Count == 0 || startAt >= page.Total)
      {
        return issues;
      }
    }
  }

  /// <summary>
  /// The connectivity check of the health page (REQ-008 AC1): <c>GET /rest/api/2/myself</c>, the user
  /// the token signs in as. Throws when Jira cannot be reached or refuses the token.
  /// </summary>
  public async Task<string> CheckConnectionAsync(CancellationToken ct = default)
  {
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, "rest/api/2/myself"), SystemName, "The signed-in user", ct);
    var user = await RestCalls.ReadAsync<JiraUser>(response, SystemName, ct);
    return $"signed in as {user.DisplayName ?? user.Name ?? "an unnamed user"}" + (user.Name is { } name && user.DisplayName is not null ? $" ({name})" : "");
  }

  /// <summary>
  /// The issue's page in Jira's web UI, <c>&lt;base URL&gt;/browse/&lt;key&gt;</c> (REQ-002 AC28, docs/api-notes/jira.md).
  /// </summary>
  /// <param name="baseUri">Jira's base URL with a trailing slash (<see cref="Http.ConnectorOptions.BaseUri"/>).</param>
  public static Uri BrowseUrl(Uri baseUri, string key) => new(baseUri, "browse/" + Uri.EscapeDataString(key));

  public async Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default)
  {
    var path = $"rest/api/2/issue/{RestCalls.Segment(key)}?fields={Fields}";
    var response = await RestCalls.SendOrNullAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, ct);
    if (response is null)
    {
      return null;
    }

    var issue = await RestCalls.ReadAsync<JiraIssue>(response, SystemName, ct);
    return ToIssue(issue, await ListCommentsAsync(key, ct));
  }

  public async Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default)
  {
    var request = RestCalls.Request(HttpMethod.Post, $"rest/api/2/issue/{RestCalls.Segment(issueKey)}/comment", new JiraCommentRequest(body));
    var response = await RestCalls.SendAsync(http, request, SystemName, $"Issue {issueKey}", ct);
    return ToComment(await RestCalls.ReadAsync<JiraComment>(response, SystemName, ct));
  }

  public async Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default)
  {
    var project = parentKey[..parentKey.LastIndexOf('-')];
    var body = new JiraCreateIssueRequest<JiraSubTaskFields>(new JiraSubTaskFields(
      new JiraKeyRef(project), new JiraKeyRef(parentKey), summary, description, new JiraNameRef(options.SubTaskIssueType)));
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, "rest/api/2/issue", body), SystemName, $"Issue {parentKey}", ct);
    var created = await RestCalls.ReadAsync<JiraCreatedIssue>(response, SystemName, ct);

    // The create response carries only id, key and self; read the issue back for its status and type.
    return await GetIssueAsync(created.Key, ct)
      ?? throw new ConnectorException(SystemName, null, $"created issue {created.Key} cannot be read back");
  }

  public async Task<Issue> CreateIssueAsync(string projectKey, string summary, string description, CancellationToken ct = default)
  {
    if (!ProjectKey().IsMatch(projectKey))
    {
      throw new ArgumentException($"'{projectKey}' is not a Jira project key", nameof(projectKey));
    }

    var body = new JiraCreateIssueRequest<JiraIssueFields>(new JiraIssueFields(
      new JiraKeyRef(projectKey), summary, description, new JiraNameRef(options.FeatureIssueType)));
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, "rest/api/2/issue", body), SystemName, $"Project {projectKey}", ct);
    var created = await RestCalls.ReadAsync<JiraCreatedIssue>(response, SystemName, ct);
    return await GetIssueAsync(created.Key, ct)
      ?? throw new ConnectorException(SystemName, null, $"created issue {created.Key} cannot be read back");
  }

  /// <summary>Parses Jira's timestamp format, e.g. <c>2012-07-06T18:30:00.000+0000</c>.</summary>
  public static DateTimeOffset ParseTime(string value) =>
    DateTimeOffset.Parse(OffsetWithoutColon().Replace(value, "$1:$2"), CultureInfo.InvariantCulture);

  // Comments come from their own paginated resource: its shape is defined in the
  // OpenAPI spec, while the shape of fields.comment differs between the docs' examples.
  private async Task<IReadOnlyList<IssueComment>> ListCommentsAsync(string key, CancellationToken ct)
  {
    var comments = new List<IssueComment>();
    var startAt = 0;
    while (true)
    {
      var path = $"rest/api/2/issue/{RestCalls.Segment(key)}/comment?startAt={startAt}&maxResults={options.PageSize}";
      var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, $"Issue {key}", ct);
      var page = await RestCalls.ReadAsync<JiraCommentPage>(response, SystemName, ct);
      comments.AddRange(page.Comments.Select(ToComment));
      startAt += page.Comments.Count;
      if (page.Comments.Count == 0 || startAt >= page.Total)
      {
        return comments;
      }
    }
  }

  private Issue ToIssue(JiraIssue issue, IReadOnlyList<IssueComment> comments)
  {
    var fields = issue.Fields;
    return new Issue(
      issue.Key,
      Nested(fields, "issuetype", "name") ?? "",
      Text(fields, "summary") ?? "",
      Text(fields, "description") ?? "",
      Nested(fields, "status", "name") ?? "",
      // UNVERIFIED: the docs do not show the read shape of the parent field; Jira returns parent.key for sub-tasks in practice.
      Nested(fields, "parent", "key"),
      AcceptanceCriteria(fields),
      comments);
  }

  private IReadOnlyList<string> AcceptanceCriteria(JsonElement fields)
  {
    if (string.IsNullOrWhiteSpace(options.AcceptanceCriteriaField) || Text(fields, options.AcceptanceCriteriaField) is not { } text)
    {
      return [];
    }

    return text.Split('\n')
      .Select(line => ListMarker().Replace(line, "").Trim())
      .Where(line => line.Length > 0)
      .ToList();
  }

  private static IssueComment ToComment(JiraComment comment) => new(
    comment.Id,
    comment.Author?.Name ?? "",
    comment.Body ?? "",
    comment.Created is null ? DateTimeOffset.MinValue : ParseTime(comment.Created));

  private static string? Text(JsonElement fields, string name) =>
    fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
      ? value.GetString()
      : null;

  private static string? Nested(JsonElement fields, string name, string property) =>
    fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object
      ? Text(value, property)
      : null;

  [GeneratedRegex("^[A-Z][A-Z0-9_]*$")]
  private static partial Regex ProjectKey();

  [GeneratedRegex(@"([+-]\d{2})(\d{2})$")]
  private static partial Regex OffsetWithoutColon();

  // "* item", "- item", "# item" and "1. item" become "item".
  [GeneratedRegex(@"^\s*(?:[*#-]+|\d+[.)])\s*")]
  private static partial Regex ListMarker();
}
