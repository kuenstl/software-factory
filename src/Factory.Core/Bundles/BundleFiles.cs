using System.Text.Json;
using System.Text.Json.Serialization;

namespace Factory.Core.Bundles;

/// <summary>File names inside a bundle and how <c>run.json</c> is written and read.</summary>
public static class BundleFiles
{
  public const string Task = "task.md";
  public const string Spec = "spec.md";

  /// <summary>The approved plan (REQ-034 AC9). Not in <see cref="RequiredFiles"/>: bundles built before plans have none.</summary>
  public const string Plan = "plan.md";
  public const string Prompt = "prompt.md";

  /// <summary>The accepted review findings a review fix run addresses (REQ-nj7d AC3), as untrusted data.</summary>
  public const string Findings = "findings.md";

  /// <summary>The diff of the pull request a review fix run changes (REQ-nj7d AC3).</summary>
  public const string PullRequestDiff = "pull-request.diff";

  /// <summary>The run's change so far, which a critic round's workspace already holds (REQ-mj26 AC4).</summary>
  public const string ChangeDiff = "change.diff";
  public const string ImpactFiles = "impact-files.txt";
  public const string Manifest = "run.json";
  public const string Skills = "skills";

  /// <summary>The folder of the visible feature files (REQ-038); the only place a <c>.feature</c> file may be.</summary>
  public const string Features = "features";

  public static readonly IReadOnlyList<string> RequiredFiles = [Task, Spec, Prompt, ImpactFiles, Manifest];

  public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
  {
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
  };

  /// <summary>Reads a bundle folder back into a <see cref="ContextBundle"/>.</summary>
  /// <exception cref="InvalidDataException">A file is missing or run.json cannot be read.</exception>
  public static ContextBundle Read(string directory)
  {
    foreach (var file in RequiredFiles.Where(f => !File.Exists(Path.Combine(directory, f))))
    {
      throw new InvalidDataException($"Bundle {directory} has no {file}");
    }

    RunManifest manifest;
    try
    {
      manifest = JsonSerializer.Deserialize<RunManifest>(File.ReadAllText(Path.Combine(directory, Manifest)), Json)
        ?? throw new InvalidDataException($"{Manifest} is empty");
    }
    catch (JsonException e)
    {
      throw new InvalidDataException($"{Manifest} cannot be read: {e.Message}", e);
    }

    return new ContextBundle(
      directory,
      File.ReadAllText(Path.Combine(directory, Task)),
      File.ReadAllText(Path.Combine(directory, Spec)),
      File.ReadAllText(Path.Combine(directory, Prompt)),
      File.ReadAllLines(Path.Combine(directory, ImpactFiles)).Where(l => l.Length > 0).ToList(),
      manifest,
      File.Exists(Path.Combine(directory, Plan)) ? File.ReadAllText(Path.Combine(directory, Plan)) : "");
  }
}
