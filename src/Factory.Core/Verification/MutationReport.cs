using System.Text.Json;

namespace Factory.Core.Verification;

/// <summary>
/// Reads Stryker's JSON report (the mutation-testing-elements schema, docs/api-notes/stryker.md) into a
/// <see cref="MutationResult"/> (REQ-bgg8 AC3, AC5). Statuses other than Killed, Timeout, Survived and NoCoverage
/// (Ignored, CompileError, RuntimeError, Pending) do not count.
/// </summary>
public static class MutationReport
{
  /// <summary>How many surviving mutants the summary names.</summary>
  public const int MaxSurvivors = 20;

  /// <param name="json">The report's text.</param>
  /// <param name="root">The checkout; file paths in the summary are made relative to it.</param>
  /// <exception cref="JsonException">The text is not a report.</exception>
  public static MutationResult Parse(string json, string root)
  {
    using var document = JsonDocument.Parse(json);
    if (!document.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object)
    {
      throw new JsonException("The report has no files.");
    }

    int killed = 0, survived = 0, noCoverage = 0, timeout = 0;
    var survivors = new List<string>();
    foreach (var file in files.EnumerateObject().OrderBy(f => f.Name, StringComparer.Ordinal))
    {
      if (!file.Value.TryGetProperty("mutants", out var mutants) || mutants.ValueKind != JsonValueKind.Array)
      {
        continue;
      }

      foreach (var mutant in mutants.EnumerateArray())
      {
        switch (Text(mutant, "status"))
        {
          case "Killed":
            killed++;
            break;
          case "Timeout":
            timeout++;
            break;
          case "Survived":
            survived++;
            survivors.Add(Survivor(Relative(file.Name, root), mutant, "survived"));
            break;
          case "NoCoverage":
            noCoverage++;
            survivors.Add(Survivor(Relative(file.Name, root), mutant, "no test covers it"));
            break;
        }
      }
    }

    var lines = survivors.Take(MaxSurvivors).ToList();
    if (survivors.Count > MaxSurvivors)
    {
      lines.Add($"… and {survivors.Count - MaxSurvivors} more");
    }

    return new MutationResult(true, killed, survived, noCoverage, timeout, string.Join('\n', lines));
  }

  private static string Survivor(string path, JsonElement mutant, string what)
  {
    var line = mutant.TryGetProperty("location", out var location) && location.TryGetProperty("start", out var start)
      && start.TryGetProperty("line", out var number) && number.TryGetInt32(out var n) ? $":{n}" : "";
    return $"{path}{line} {Text(mutant, "mutatorName") ?? "mutation"} {what}";
  }

  private static string? Text(JsonElement element, string name) =>
    element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

  /// <summary>The path relative to <paramref name="root"/> with forward slashes; a path outside it stays as it is.</summary>
  internal static string Relative(string path, string root)
  {
    var full = Path.GetFullPath(root);
    var relative = Path.GetRelativePath(full, path);
    return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative.Replace('\\', '/');
  }
}
