using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.Jira;

/// <summary>
/// Jira Data Center over REST API 2 (REQ-015). Every endpoint is listed in
/// docs/api-notes/jira.md. Authenticates with a personal access token as bearer
/// token (added by <see cref="BearerTokenHandler"/>, never by this class). The project's
/// issue types, extra fields and workflow come from <see cref="JiraOptions"/> (REQ-jby9, ADR-gcr8).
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

    var jql = Uri.EscapeDataString(Jql(projectKey) + " ORDER BY key ASC");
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

  public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => GetIssueAsync(key, withComments: true, ct);

  private async Task<Issue?> GetIssueAsync(string key, bool withComments, CancellationToken ct)
  {
    var path = $"rest/api/2/issue/{RestCalls.Segment(key)}?fields={Fields}";
    var response = await RestCalls.SendOrNullAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, ct);
    if (response is null)
    {
      return null;
    }

    var issue = await RestCalls.ReadAsync<JiraIssue>(response, SystemName, ct);
    return ToIssue(issue, withComments ? await ListCommentsAsync(key, ct) : []);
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
    var fields = NewFields(project, summary, description, options.SubTaskIssueType, options.SubTaskFields);
    fields["parent"] = new JsonObject { ["key"] = parentKey };
    return await CreateAsync(fields, $"Issue {parentKey}", ct);
  }

  public async Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default)
  {
    if (!ProjectKey().IsMatch(projectKey))
    {
      throw new ArgumentException($"'{projectKey}' is not a Jira project key", nameof(projectKey));
    }

    var types = FeatureIssueTypes;
    var type = issue.IssueType is null ? types[0]
      : types.FirstOrDefault(t => string.Equals(t, issue.IssueType.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"'{issue.IssueType}' is not one of the issue types of a new feature ({string.Join(", ", types)})", nameof(issue));
    var fields = NewFields(projectKey, issue.Summary, issue.Description, type, options.FeatureFields);
    if (!string.IsNullOrWhiteSpace(options.AcceptanceCriteriaField) && issue.AcceptanceCriteria.Count > 0)
    {
      // One per line with a list marker, as the sync reads them back (AcceptanceCriteria below).
      fields[options.AcceptanceCriteriaField] = string.Join('\n', issue.AcceptanceCriteria.Select(c => "* " + c.Trim()));
    }

    var epic = IsEpic(type);
    if (epic && !string.IsNullOrWhiteSpace(options.EpicNameField))
    {
      fields[options.EpicNameField] = issue.Summary;
    }
    else if (!epic && !string.IsNullOrWhiteSpace(options.EpicLinkField) && await FirstEpicAsync(issue.RelatedIssues, ct) is { } epicKey)
    {
      // UNVERIFIED: the Epic Link field takes the epic's key as a string; Jira Software's field, not in the platform REST docs.
      fields[options.EpicLinkField] = epicKey;
    }

    return await CreateAsync(fields, $"Project {projectKey}", ct);
  }

  public IReadOnlyList<string> FeatureIssueTypes => options.FeatureTypes();

  public string? StatusFor(WorkflowStep workflowStep) => (workflowStep switch
  {
    WorkflowStep.SpecApproved => options.Workflow.SpecApproved,
    WorkflowStep.RunStarted => options.Workflow.RunStarted,
    WorkflowStep.PullRequestOpened => options.Workflow.PullRequestOpened,
    _ => null,
  }) is { } status && !string.IsNullOrWhiteSpace(status) ? status.Trim() : null;

  /// <summary>
  /// <c>GET /rest/api/2/issue/{key}/transitions</c>, then <c>POST</c> the id of the one whose target status is
  /// <paramref name="status"/> (REQ-jby9 AC6).
  /// </summary>
  public async Task TransitionAsync(string issueKey, string status, CancellationToken ct = default)
  {
    var current = await GetIssueAsync(issueKey, withComments: false, ct) ?? throw new KeyNotFoundException($"Issue {issueKey} does not exist");
    if (string.Equals(current.Status, status, StringComparison.OrdinalIgnoreCase))
    {
      return;
    }

    var path = $"rest/api/2/issue/{RestCalls.Segment(issueKey)}/transitions";
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, $"Issue {issueKey}", ct);
    var transitions = await RestCalls.ReadAsync<JiraTransitions>(response, SystemName, ct);
    var transition = transitions.Transitions.FirstOrDefault(t => string.Equals(t.To?.Name, status, StringComparison.OrdinalIgnoreCase))
      ?? throw new InvalidOperationException($"{issueKey} has no transition from '{current.Status}' to '{status}'"
        + (transitions.Transitions.Count == 0 ? "" : $" (it can go to {string.Join(", ", transitions.Transitions.Select(t => $"'{t.To?.Name}'").Distinct())})"));
    using var _ = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, path, new JiraTransitionRequest(new JiraTransitionRef(transition.Id))), SystemName, $"Issue {issueKey}", ct);
  }

  /// <summary>
  /// The health page's Jira check (REQ-008 AC1, REQ-jby9 AC7): the user the token signs in as, then whether
  /// <paramref name="projectKey"/> takes the issues the factory creates. Throws naming every problem.
  /// </summary>
  public async Task<string> CheckProjectAsync(string projectKey, CancellationToken ct = default)
  {
    var user = await CheckConnectionAsync(ct);
    var problems = new List<string>();
    var types = await ReadCreateMetaAsync(projectKey, problems, ct);
    if (types is not null)
    {
      problems.AddRange(JiraProjectCheck.Problems(options, types));
    }

    if (!string.IsNullOrWhiteSpace(options.Jql) && ProjectKey().IsMatch(projectKey))
    {
      var path = $"rest/api/2/search?jql={Uri.EscapeDataString(Jql(projectKey))}&maxResults=0&fields=summary";
      try
      {
        (await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, $"Project {projectKey}", ct)).Dispose();
      }
      catch (ConnectorException e) when (e.Status == HttpStatusCode.BadRequest)
      {
        problems.Add($"{JiraOptions.Section}:Jql is not valid JQL ({e.Message})");
      }
    }

    if (problems.Count > 0)
    {
      throw new ConnectorException(SystemName, null, $"{user}, but project {projectKey} does not fit the factory: {string.Join("; ", problems)}");
    }

    return $"{user}; {projectKey} takes {string.Join(", ", JiraProjectCheck.CreatedTypes(options))}";
  }

  /// <summary>The sync's search without its order: the project, and the configured condition (REQ-jby9 AC2).</summary>
  private string Jql(string projectKey) =>
    string.IsNullOrWhiteSpace(options.Jql) ? $"project = \"{projectKey}\"" : $"project = \"{projectKey}\" AND ({options.Jql.Trim()})";

  private bool IsEpic(string issueType) => string.Equals(issueType, options.EpicIssueType, StringComparison.OrdinalIgnoreCase);

  private static JsonObject NewFields(string project, string summary, string description, string issueType, IReadOnlyDictionary<string, string> extra)
  {
    var fields = new JsonObject();
    // The configured fields first, so the factory's own always win (JiraOptions.Problems refuses them anyway).
    foreach (var (id, value) in extra)
    {
      fields[id] = JsonNode.Parse(value);
    }

    fields["project"] = new JsonObject { ["key"] = project };
    fields["summary"] = summary;
    fields["description"] = description;
    fields["issuetype"] = new JsonObject { ["name"] = issueType };
    return fields;
  }

  private async Task<Issue> CreateAsync(JsonObject fields, string what, CancellationToken ct)
  {
    var body = new JsonObject { ["fields"] = fields };
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, "rest/api/2/issue", body), SystemName, what, ct);
    var created = await RestCalls.ReadAsync<JiraCreatedIssue>(response, SystemName, ct);

    // The create response carries only id, key and self; read the issue back for its status and type.
    return await GetIssueAsync(created.Key, ct)
      ?? throw new ConnectorException(SystemName, null, $"created issue {created.Key} cannot be read back");
  }

  // The first Jira key among the feature's related issues whose type is the epic type; an issue that
  // cannot be read (another tracker's reference, a deleted issue) is passed over.
  private async Task<string?> FirstEpicAsync(IReadOnlyList<string> keys, CancellationToken ct)
  {
    foreach (var key in keys.Where(k => IssueKey().IsMatch(k)))
    {
      var response = await RestCalls.SendOrNullAsync(http, RestCalls.Request(HttpMethod.Get, $"rest/api/2/issue/{RestCalls.Segment(key)}?fields=issuetype"), SystemName, ct);
      if (response is not null && IsEpic(Nested((await RestCalls.ReadAsync<JiraIssue>(response, SystemName, ct)).Fields, "issuetype", "name") ?? ""))
      {
        return key;
      }
    }

    return null;
  }

  // GET createmeta/{project}/issuetypes and, for each type the factory creates, its fields (Jira 8.4+).
  private async Task<List<JiraProjectCheck.IssueTypeMeta>?> ReadCreateMetaAsync(string projectKey, List<string> problems, CancellationToken ct)
  {
    var root = $"rest/api/2/issue/createmeta/{RestCalls.Segment(projectKey)}/issuetypes";
    List<JiraCreateMetaIssueType> types;
    try
    {
      types = await ReadPagesAsync<JiraCreateMetaIssueType>(root, $"Project {projectKey}", ct);
    }
    catch (Exception e) when (e is KeyNotFoundException || (e is ConnectorException c && c.Status == HttpStatusCode.BadRequest))
    {
      problems.Add($"project {projectKey} does not exist or the factory's user cannot create issues in it");
      return null;
    }

    var wanted = JiraProjectCheck.CreatedTypes(options);
    var result = new List<JiraProjectCheck.IssueTypeMeta>();
    foreach (var type in types)
    {
      var fields = wanted.Contains(type.Name ?? "", StringComparer.OrdinalIgnoreCase)
        ? await ReadPagesAsync<JiraFieldMeta>($"{root}/{RestCalls.Segment(type.Id)}", $"Issue type {type.Name}", ct)
        : [];
      result.Add(new JiraProjectCheck.IssueTypeMeta(type.Name ?? "", type.Subtask,
        fields.Select(f => new JiraProjectCheck.FieldMeta(f.FieldId ?? "", f.Name ?? f.FieldId ?? "", f.Required, f.HasDefaultValue)).ToList()));
    }

    return result;
  }

  private async Task<List<T>> ReadPagesAsync<T>(string path, string what, CancellationToken ct)
  {
    var values = new List<T>();
    while (true)
    {
      var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, $"{path}?startAt={values.Count}&maxResults={options.PageSize}"), SystemName, what, ct);
      var page = await RestCalls.ReadAsync<JiraPage<T>>(response, SystemName, ct);
      values.AddRange(page.Values);
      if (page.Last || page.IsLast == true || page.Values.Count == 0 || (page.Total is { } total && values.Count >= total))
      {
        return values;
      }
    }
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
      comments)
    {
      // REQ-jby9 AC1: Jira's own flag, whatever the type is called; the configured name when it is missing.
      IsSubTask = SubTaskFlag(fields) ?? string.Equals(Nested(fields, "issuetype", "name"), options.SubTaskIssueType, StringComparison.OrdinalIgnoreCase),
    };
  }

  private static bool? SubTaskFlag(JsonElement fields) =>
    fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("issuetype", out var type) && type.ValueKind == JsonValueKind.Object
      && type.TryGetProperty("subtask", out var flag) && flag.ValueKind is JsonValueKind.True or JsonValueKind.False
      ? flag.GetBoolean()
      : null;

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

  [GeneratedRegex("^[A-Z][A-Z0-9_]*-[0-9]+$")]
  private static partial Regex IssueKey();

  [GeneratedRegex(@"([+-]\d{2})(\d{2})$")]
  private static partial Regex OffsetWithoutColon();

  // "* item", "- item", "# item" and "1. item" become "item".
  [GeneratedRegex(@"^\s*(?:[*#-]+|\d+[.)])\s*")]
  private static partial Regex ListMarker();
}
