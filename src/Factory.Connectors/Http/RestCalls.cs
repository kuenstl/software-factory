using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Factory.Core.Ports;

namespace Factory.Connectors.Http;

/// <summary>
/// The small amount of HTTP plumbing the REST clients share: JSON
/// settings, URL escaping and turning error responses into
/// <see cref="KeyNotFoundException"/> (404) or <see cref="ConnectorException"/>.
/// </summary>
internal static class RestCalls
{
  public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
  {
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
  };

  /// <summary>Escapes one path segment, e.g. a project key or an issue key.</summary>
  public static string Segment(string value) => Uri.EscapeDataString(value);

  public static HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string accept = "application/json")
  {
    var request = new HttpRequestMessage(method, path);
    request.Headers.Accept.ParseAdd(accept);
    if (body is not null)
    {
      request.Content = JsonContent.Create(body, body.GetType(), options: Json);
    }

    return request;
  }

  /// <summary>Sends the request; <c>null</c> on 404, the response on success, otherwise throws.</summary>
  public static async Task<HttpResponseMessage?> SendOrNullAsync(HttpClient http, HttpRequestMessage request, string system, CancellationToken ct)
  {
    var response = await http.SendAsync(request, ct);
    if (response.StatusCode == HttpStatusCode.NotFound)
    {
      response.Dispose();
      return null;
    }

    if (!response.IsSuccessStatusCode)
    {
      var detail = await ErrorDetailAsync(response, ct);
      response.Dispose();
      throw new ConnectorException(system, response.StatusCode, $"{request.Method} {request.RequestUri?.AbsolutePath} failed with {(int)response.StatusCode}{detail}");
    }

    return response;
  }

  /// <summary>Like <see cref="SendOrNullAsync"/>, but 404 throws <see cref="KeyNotFoundException"/> naming <paramref name="what"/>.</summary>
  public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage request, string system, string what, CancellationToken ct) =>
    await SendOrNullAsync(http, request, system, ct) ?? throw new KeyNotFoundException($"{what} does not exist");

  public static async Task<T> ReadAsync<T>(HttpResponseMessage response, string system, CancellationToken ct)
  {
    using (response)
    {
      try
      {
        return await response.Content.ReadFromJsonAsync<T>(Json, ct)
          ?? throw new ConnectorException(system, response.StatusCode, "empty response body");
      }
      catch (JsonException e)
      {
        // E.g. an SSO or proxy login page answered with 200 instead of the system itself.
        var type = response.Content.Headers.ContentType?.MediaType ?? "no content type";
        throw new ConnectorException(system, response.StatusCode, $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.AbsolutePath} answered with a body that is not the expected JSON ({type}): {e.Message}");
      }
    }
  }

  // Jira: {"errorMessages":[...],"errors":{field:msg}}; Bitbucket: {"errors":[{"message":...}]};
  // GitHub: {"message":...,"errors":[{"message"?:...}]} (UNVERIFIED: no documented schema); TeamCity: plain text.
  private static async Task<string> ErrorDetailAsync(HttpResponseMessage response, CancellationToken ct)
  {
    var text = await response.Content.ReadAsStringAsync(ct);
    if (string.IsNullOrWhiteSpace(text))
    {
      return "";
    }

    var messages = new List<string>();
    try
    {
      using var doc = JsonDocument.Parse(text);
      var root = doc.RootElement;
      if (root.ValueKind == JsonValueKind.Object)
      {
        if (root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
        {
          messages.Add(message.GetString()!);
        }

        if (root.TryGetProperty("errorMessages", out var jiraMessages) && jiraMessages.ValueKind == JsonValueKind.Array)
        {
          messages.AddRange(jiraMessages.EnumerateArray().Select(m => m.ToString()));
        }

        if (root.TryGetProperty("errors", out var errors))
        {
          if (errors.ValueKind == JsonValueKind.Array)
          {
            messages.AddRange(errors.EnumerateArray()
              .Select(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var m) ? m.ToString() : e.ToString()));
          }
          else if (errors.ValueKind == JsonValueKind.Object)
          {
            messages.AddRange(errors.EnumerateObject().Select(p => $"{p.Name}: {p.Value}"));
          }
        }
      }
    }
    catch (JsonException)
    {
      messages.Add(text.Length > 300 ? text[..300] : text);
    }

    return messages.Count == 0 ? "" : ": " + string.Join("; ", messages);
  }
}
