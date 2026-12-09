using System.Net;
using System.Text;
using Factory.Connectors.Http;
using Factory.Core.Secrets;

namespace Factory.Tests.Support;

/// <summary>
/// Replays recorded responses (tests/Factory.Tests/Connectors/Recorded) in
/// order and records every request, so a test checks both what the client
/// sends and how it reads the answer. An unexpected request fails the test.
/// </summary>
public sealed class RecordedHttp : HttpMessageHandler
{
  public const string Token = "test-token-0f3c";

  private readonly Queue<Exchange> _exchanges = new();

  public List<SentRequest> Requests { get; } = [];

  /// <summary>Expects <paramref name="method"/> on <paramref name="pathAndQuery"/> (escaped, as on the wire) and answers with a recorded file.</summary>
  public RecordedHttp Expect(HttpMethod method, string pathAndQuery, HttpStatusCode status, string? recordedFile = null, string contentType = "application/json")
  {
    var body = recordedFile is null ? "" : File.ReadAllText(RepositoryRoot.Combine("tests", "Factory.Tests", "Connectors", "Recorded", recordedFile));
    _exchanges.Enqueue(new Exchange(method, pathAndQuery, status, Encoding.UTF8.GetBytes(body), contentType));
    return this;
  }

  /// <summary>Expects <paramref name="method"/> on <paramref name="pathAndQuery"/> and answers with <paramref name="body"/>, e.g. a zip.</summary>
  public RecordedHttp ExpectBytes(HttpMethod method, string pathAndQuery, HttpStatusCode status, byte[] body, string contentType = "application/zip")
  {
    _exchanges.Enqueue(new Exchange(method, pathAndQuery, status, body, contentType));
    return this;
  }

  /// <summary>A client for <paramref name="baseUrl"/> whose requests pass the real <see cref="BearerTokenHandler"/>.</summary>
  public HttpClient Client(string baseUrl) =>
    new(new BearerTokenHandler(new StaticSecrets(Token), "token") { InnerHandler = this }) { BaseAddress = new Uri(baseUrl) };

  public bool AllUsed => _exchanges.Count == 0;

  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
    var sent = new SentRequest(request.Method, request.RequestUri!.PathAndQuery, request.Headers.Authorization?.ToString(), request.Headers.Accept.ToString(), body, request.Content?.Headers.ContentType?.MediaType,
      request.Headers.ToDictionary(h => h.Key, h => string.Join(" ", h.Value), StringComparer.OrdinalIgnoreCase));
    Requests.Add(sent);
    if (!_exchanges.TryDequeue(out var next) || next.Method != sent.Method || next.PathAndQuery != sent.PathAndQuery)
    {
      throw new InvalidOperationException($"Unexpected request {sent.Method} {sent.PathAndQuery}; expected {(next is null ? "nothing" : $"{next.Method} {next.PathAndQuery}")}");
    }

    var content = new ByteArrayContent(next.Body);
    content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(next.ContentType) { CharSet = next.ContentType == "application/zip" ? null : "utf-8" };
    return new HttpResponseMessage(next.Status) { Content = content };
  }

  public sealed record SentRequest(HttpMethod Method, string PathAndQuery, string? Authorization, string Accept, string? Body, string? ContentType, IReadOnlyDictionary<string, string> Headers);

  private sealed record Exchange(HttpMethod Method, string PathAndQuery, HttpStatusCode Status, byte[] Body, string ContentType);
}

/// <summary>A secret provider with one value for every name.</summary>
public sealed class StaticSecrets(string value) : ISecretProvider
{
  public Task<string> GetSecretAsync(string name, CancellationToken ct = default) => Task.FromResult(value);
}
