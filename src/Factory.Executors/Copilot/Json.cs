using System.Text.Json;

namespace Factory.Executors.Copilot;

/// <summary>Reads a model's JSON answer, which is untrusted: every value only when it has the expected JSON type.</summary>
internal static class Json
{
  /// <summary>The first <c>{</c> to the last <c>}</c> of <paramref name="message"/> as a JSON object, or <c>null</c>.</summary>
  public static JsonDocument? Object(string? message)
  {
    var text = message ?? "";
    var start = text.IndexOf('{');
    var end = text.LastIndexOf('}');
    if (start < 0 || end <= start)
    {
      return null;
    }

    try
    {
      var document = JsonDocument.Parse(text[start..(end + 1)]);
      if (document.RootElement.ValueKind == JsonValueKind.Object)
      {
        return document;
      }

      document.Dispose();
      return null;
    }
    catch (JsonException)
    {
      return null;
    }
  }

  public static string? Text(JsonElement element, string name) =>
    element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

  public static IEnumerable<JsonElement> Array(JsonElement element, string name) =>
    element.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];

  public static IEnumerable<string> Strings(JsonElement element, string name) =>
    Array(element, name).Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!);
}
