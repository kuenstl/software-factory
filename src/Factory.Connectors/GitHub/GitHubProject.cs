using System.Text.Json.Nodes;

namespace Factory.Connectors.GitHub;

/// <summary>An issue's card on the board.</summary>
internal sealed record BoardItem(string ItemId, int Number, string Title, string Body, string State, string Repository, string? Column);

/// <summary>The board's id, its Status field and that field's columns (option ids by name).</summary>
internal sealed record BoardField(string ProjectId, string FieldId, IReadOnlyDictionary<string, string> Options);

/// <summary>
/// Reads and writes one Projects (v2) board over GraphQL (schema from @octokit/graphql-schema
/// 15.26.1; docs/api-notes.md). Items are read 100 at a time until the last page.
/// </summary>
internal sealed class GitHubProject(HttpClient http, GitHubOptions options)
{
  private GitHubProjectOptions Board => options.Project;

  private string OwnerField => Board.OwnerType.Equals("user", StringComparison.OrdinalIgnoreCase) ? "user" : "organization";

  private object Variables(object? extra = null)
  {
    var variables = new Dictionary<string, object?>
    {
      ["owner"] = Board.Owner ?? options.Owner,
      ["number"] = Board.Number,
      ["field"] = Board.StatusField,
    };
    foreach (var property in extra?.GetType().GetProperties() ?? [])
    {
      variables[property.Name] = property.GetValue(extra);
    }

    return variables;
  }

  private JsonNode Project(JsonNode data) =>
    data[OwnerField]?["projectV2"] ?? throw new KeyNotFoundException($"Project {Board.Number} of {Board.Owner ?? options.Owner} does not exist or the token cannot read it");

  public async Task<IReadOnlyList<BoardItem>> ItemsAsync(CancellationToken ct)
  {
    var query = $$"""
      query($owner: String!, $number: Int!, $field: String!, $after: String) {
        {{OwnerField}}(login: $owner) {
          projectV2(number: $number) {
            items(first: 100, after: $after) {
              pageInfo { hasNextPage endCursor }
              nodes {
                id
                fieldValueByName(name: $field) { ... on ProjectV2ItemFieldSingleSelectValue { name } }
                content { ... on Issue { number title body state repository { nameWithOwner } } }
              }
            }
          }
        }
      }
      """;
    var items = new List<BoardItem>();
    string? after = null;
    do
    {
      var page = Project(await GitHubApi.GraphQlAsync(http, options.GraphQlUrl, query, Variables(new { after }), ct))["items"]!;
      foreach (var node in page["nodes"]!.AsArray().OfType<JsonNode>())
      {
        if (node["content"] is not JsonObject content || content["number"] is null)
        {
          continue; // a draft issue or a pull request: not a ticket
        }

        items.Add(new BoardItem(
          node["id"]!.GetValue<string>(),
          content["number"]!.GetValue<int>(),
          content["title"]?.GetValue<string>() ?? "",
          content["body"]?.GetValue<string>() ?? "",
          content["state"]?.GetValue<string>() ?? "",
          content["repository"]?["nameWithOwner"]?.GetValue<string>() ?? "",
          node["fieldValueByName"]?["name"]?.GetValue<string>()));
      }

      after = page["pageInfo"]!["hasNextPage"]!.GetValue<bool>() ? page["pageInfo"]!["endCursor"]!.GetValue<string>() : null;
    }
    while (after is not null);

    return items;
  }

  public async Task<BoardField> FieldAsync(CancellationToken ct)
  {
    var query = $$"""
      query($owner: String!, $number: Int!, $field: String!) {
        {{OwnerField}}(login: $owner) {
          projectV2(number: $number) {
            id
            field(name: $field) { ... on ProjectV2SingleSelectField { id options { id name } } }
          }
        }
      }
      """;
    var project = Project(await GitHubApi.GraphQlAsync(http, options.GraphQlUrl, query, Variables(), ct));
    var field = project["field"] as JsonObject;
    if (field?["id"] is null)
    {
      throw new InvalidOperationException($"Project {Board.Number} has no single-select field {Board.StatusField}");
    }

    var columns = field["options"]!.AsArray().OfType<JsonNode>()
      .ToDictionary(o => o["name"]!.GetValue<string>(), o => o["id"]!.GetValue<string>(), StringComparer.OrdinalIgnoreCase);
    return new BoardField(project["id"]!.GetValue<string>(), field["id"]!.GetValue<string>(), columns);
  }

  /// <summary>Adds an issue (by its node id) to the board; returns the item id.</summary>
  public async Task<string> AddAsync(string projectId, string contentId, CancellationToken ct)
  {
    const string mutation = """
      mutation($project: ID!, $content: ID!) {
        addProjectV2ItemById(input: { projectId: $project, contentId: $content }) { item { id } }
      }
      """;
    var data = await GitHubApi.GraphQlAsync(http, options.GraphQlUrl, mutation, new { project = projectId, content = contentId }, ct);
    return data["addProjectV2ItemById"]!["item"]!["id"]!.GetValue<string>();
  }

  public async Task MoveAsync(BoardField field, string itemId, string optionId, CancellationToken ct)
  {
    const string mutation = """
      mutation($project: ID!, $item: ID!, $field: ID!, $option: String!) {
        updateProjectV2ItemFieldValue(input: { projectId: $project, itemId: $item, fieldId: $field, value: { singleSelectOptionId: $option } }) { projectV2Item { id } }
      }
      """;
    await GitHubApi.GraphQlAsync(http, options.GraphQlUrl, mutation, new { project = field.ProjectId, item = itemId, field = field.FieldId, option = optionId }, ct);
  }
}
