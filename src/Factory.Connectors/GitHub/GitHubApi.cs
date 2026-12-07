using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>
/// Adds the headers every GitHub API request needs (docs/api-notes.md): the API version, the JSON
/// media type unless a request asks for another one, and a User-Agent.
/// </summary>
public sealed class GitHubHeadersHandler : DelegatingHandler
{
  public const string ApiVersion = "2026-03-10";

  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", ApiVersion);
    request.Headers.UserAgent.ParseAdd("SoftwareFactory/1.0");
    if (request.Headers.Accept.Count == 0 || request.Headers.Accept.ToString() == "application/json")
    {
      request.Headers.Accept.Clear();
      request.Headers.Accept.ParseAdd("application/vnd.github+json");
    }

    return base.SendAsync(request, cancellationToken);
  }
}

/// <summary>REST and GraphQL calls with GitHub's snake_case JSON; errors as for the other connectors.</summary>
public static class GitHubApi
{
  public const string SystemName = "GitHub";

  /// <summary>The named HTTP client with the GitHub headers and token; it does not follow redirects.</summary>
  public const string ClientName = "github";

  /// <summary>The named HTTP client for artifact storage: no token.</summary>
  public const string StorageClientName = "github-storage";

  internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
  {
    PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
  };

  internal static HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string? accept = null)
  {
    var request = new HttpRequestMessage(method, path);
    if (accept is not null)
    {
      request.Headers.Accept.ParseAdd(accept);
    }

    if (body is not null)
    {
      request.Content = JsonContent.Create(body, body.GetType(), options: Json);
    }

    return request;
  }

  internal static string RepoPath(RepositoryRef repo) => $"repos/{RestCalls.Segment(repo.ProjectKey)}/{RestCalls.Segment(repo.Slug)}";

  internal static async Task<T> SendAsync<T>(HttpClient http, HttpRequestMessage request, string what, CancellationToken ct)
  {
    using var response = await RestCalls.SendAsync(http, request, SystemName, what, ct);
    return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new ConnectorException(SystemName, response.StatusCode, "empty response body");
  }

  internal static async Task<T?> SendOrNullAsync<T>(HttpClient http, HttpRequestMessage request, CancellationToken ct)
    where T : class
  {
    using var response = await RestCalls.SendOrNullAsync(http, request, SystemName, ct);
    return response is null ? null : await response.Content.ReadFromJsonAsync<T>(Json, ct);
  }

  /// <summary>Runs a GraphQL query or mutation; GraphQL errors (HTTP 200 with <c>errors</c>) become a <see cref="ConnectorException"/>.</summary>
  internal static async Task<JsonNode> GraphQlAsync(HttpClient http, string url, string query, object variables, CancellationToken ct)
  {
    using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(new { query, variables }) };
    using var response = await RestCalls.SendAsync(http, request, SystemName, "The GraphQL endpoint", ct);
    var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct)) ?? throw new ConnectorException(SystemName, response.StatusCode, "empty GraphQL response");
    if (body["errors"] is JsonArray { Count: > 0 } errors)
    {
      var messages = string.Join("; ", errors.Select(e => e?["message"]?.GetValue<string>()).Where(m => m is not null));
      throw new ConnectorException(SystemName, HttpStatusCode.OK, "GraphQL: " + messages);
    }

    return body["data"] ?? throw new ConnectorException(SystemName, response.StatusCode, "GraphQL response without data");
  }
}

// Wire shapes, only the fields the factory reads (OpenAPI description, @octokit/openapi 24.0.0).
internal sealed record GhUser(string Login);

internal sealed record GhIssue(long Id, string NodeId, int Number, string Title, string? Body, string State, JsonElement? PullRequest, GhUser? User);

internal sealed record GhComment(long Id, string? Body, GhUser? User, DateTimeOffset CreatedAt, string? Path, int? Line);

internal sealed record GhCommitRef(string Sha);

internal sealed record GhBranch(string Name, GhCommitRef Commit);

internal sealed record GhRef(string Ref, string Sha);

internal sealed record GhPull(int Number, string Title, string? Body, string State, DateTimeOffset? MergedAt, GhUser? User, DateTimeOffset CreatedAt, GhRef Head, GhRef Base);

internal sealed record GhDispatched(long WorkflowRunId, string? HtmlUrl);

internal sealed record GhRun(long Id, string? Status, string? Conclusion, string? HtmlUrl);

internal sealed record GhArtifact(long Id, string Name, bool Expired);

internal sealed record GhArtifacts(int TotalCount, List<GhArtifact> Artifacts);
