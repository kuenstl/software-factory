using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Factory.Core.Secrets;

namespace Factory.Tests.Support;

/// <summary>
/// The Anthropic Messages API as recorded answers, for the Claude runtime's tests (ADR-0037). Each
/// request takes the next answer; every request body is kept, so a test can read what Claude was sent.
/// </summary>
public sealed class RecordedClaude : HttpMessageHandler
{
  private readonly Queue<string> _answers = new();

  public List<JsonObject> Requests { get; } = [];

  /// <summary>The headers of every request, names in lower case.</summary>
  public List<Dictionary<string, string>> Headers { get; } = [];

  public HttpClient Client() => new(this) { BaseAddress = new Uri("https://claude.test/") };

  /// <summary>Queues an answer with these content blocks (JSON) and this stop reason.</summary>
  public RecordedClaude Answer(string stopReason, params string[] blocks)
  {
    _answers.Enqueue($$$"""
      {"id":"msg_{{{_answers.Count + 1}}}","type":"message","role":"assistant","model":"claude-opus-5-5",
       "content":[{{{string.Join(",", blocks)}}}],"stop_reason":"{{{stopReason}}}","stop_sequence":null,
       "usage":{"input_tokens":100,"output_tokens":20,"cache_read_input_tokens":30,"cache_creation_input_tokens":0}}
      """);
    return this;
  }

  /// <summary>Queues a refusal.</summary>
  public RecordedClaude Refusal()
  {
    _answers.Enqueue("""
      {"id":"msg_r","type":"message","role":"assistant","model":"claude-opus-5-5","content":[],
       "stop_reason":"refusal","stop_sequence":null,"stop_details":{"type":"refusal","category":"cyber","explanation":"not this"},
       "usage":{"input_tokens":10,"output_tokens":0}}
      """);
    return this;
  }

  public static string Text(string text) => new JsonObject { ["type"] = "text", ["text"] = text }.ToJsonString();

  public static string ToolUse(string id, string name, JsonObject input) =>
    new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = input }.ToJsonString();

  /// <summary>The tool results the request at <paramref name="index"/> carried, by tool use id.</summary>
  public IReadOnlyDictionary<string, (string Content, bool IsError)> ResultsIn(int index)
  {
    var last = Requests[index]["messages"]!.AsArray()[^1]!["content"]!.AsArray();
    return last.Where(b => (string?)b!["type"] == "tool_result").ToDictionary(
      b => (string)b!["tool_use_id"]!,
      b => ((string)b!["content"]!, (bool?)b["is_error"] ?? false));
  }

  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    Headers.Add(request.Headers.Concat(request.Content!.Headers).ToDictionary(h => h.Key.ToLowerInvariant(), h => string.Join(",", h.Value)));
    Requests.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject());
    if (_answers.Count == 0)
    {
      return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("""{"type":"error","error":{"type":"invalid_request_error","message":"no recorded answer left"}}""", Encoding.UTF8, "application/json") };
    }

    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_answers.Dequeue(), Encoding.UTF8, "application/json") };
  }

  /// <summary>A secret provider that knows only the Anthropic API key.</summary>
  public sealed class Key : ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) =>
      name == "anthropic-api-key" ? Task.FromResult("sk-test") : throw new SecretNotFoundException(name);
  }
}
