using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Verification;

namespace Factory.Core.Refinement;

/// <summary>What grades a refinement's runs: its hidden features and the step definitions written for them (REQ-qj87).</summary>
public static class AcceptanceSuites
{
  /// <summary>
  /// The hidden features with the stored steps, when those were written for the current hidden scenarios; else the
  /// features alone, graded by the repository's own step definitions (ADR-0085).
  /// </summary>
  public static AcceptanceSuite For(Domain.Refinement refinement) =>
    Current(refinement) is { } steps
      ? new AcceptanceSuite(refinement.HiddenScenarios, steps.Files, steps.Project, CodeSeam.Members(steps.Seam), steps.Steps, CodeSeam.Types(steps.Seam))
      : AcceptanceSuite.Of(refinement.HiddenScenarios);

  /// <summary>Folder of a pull request's feature files in the test project (REQ-qj87 AC10).</summary>
  public static string FeatureFolder(string project, string key) => $"{project.Replace('\\', '/').Trim('/')}/Features/{key}";

  /// <summary>
  /// The second commit of a run's branch (REQ-qj87 AC10): the visible and the hidden feature files in
  /// <see cref="FeatureFolder"/> (a hidden one named <c>*-hidden.feature</c> in the <c>Hidden</c> folder below it: a rule can have both, and both name
  /// the same feature, so Reqnroll needs a namespace of its own for each), and the stored
  /// step definitions with the generated project; <c>null</c> when the refinement has no scenarios.
  /// </summary>
  public static FilesCommit? PullRequestFiles(Domain.Refinement refinement, ScenarioOptions options, string key)
  {
    if (refinement.VisibleScenarios.Count == 0 && refinement.HiddenScenarios.Count == 0)
    {
      return null;
    }

    var steps = Current(refinement);
    var folder = FeatureFolder(steps?.Project ?? options.Project, key);
    var files = refinement.VisibleScenarios.Select(f => new GeneratedFile { Path = $"{folder}/{Name(f.FileName)}", Content = f.Content })
      .Concat(refinement.HiddenScenarios.Select(f => new GeneratedFile { Path = $"{folder}/Hidden/{Stem(f.FileName)}-hidden.feature", Content = f.Content }))
      .Concat(steps?.Files.Select(f => new GeneratedFile { Path = f.Path, Content = f.Content }) ?? [])
      .ToList();
    return new FilesCommit($"Acceptance scenarios for {key}", files);
  }

  /// <summary>
  /// The paths a run's patch must not touch (REQ-qj87 AC9): the stored step definitions, the generated project's folder
  /// and the folder the pull request's feature files go to.
  /// </summary>
  public static IReadOnlyCollection<string> GuardedPaths(Domain.Refinement refinement, ScenarioOptions options, string key)
  {
    var steps = Current(refinement);
    var paths = new List<string> { FeatureFolder(steps?.Project ?? options.Project, key) + "/" };
    if (steps is not null)
    {
      paths.AddRange(steps.Files.Select(f => f.Path));
      if (steps.ProjectGenerated && steps.Project is { Length: > 0 } project)
      {
        paths.Add(project.Replace('\\', '/').Trim('/') + "/");
      }
    }

    return paths;
  }

  /// <summary>
  /// The step folder verification puts back to the base commit before a refinement's hidden scenarios run (REQ-qj87
  /// AC23); none without hidden scenarios.
  /// </summary>
  public static IReadOnlyCollection<string> RestoredFolders(Domain.Refinement refinement, ScenarioOptions options) =>
    refinement.HiddenScenarios.Count == 0 ? [] : [(Current(refinement)?.Steps is { Length: > 0 } steps ? steps : options.Steps).Replace('\\', '/').Trim('/') + "/"];

  /// <summary>What the second commit adds, for the pull request's report.</summary>
  public static string Describe(FilesCommit files)
  {
    var features = files.Files.Count(f => f.Path.EndsWith(".feature", StringComparison.Ordinal));
    var hidden = files.Files.Count(f => f.Path.EndsWith("-hidden.feature", StringComparison.Ordinal));
    var code = files.Files.Where(f => !f.Path.EndsWith(".feature", StringComparison.Ordinal)).Select(f => $"`{f.Path}`").ToList();
    return $"The commit \"{files.Message}\" adds {features - hidden} visible and {hidden} hidden feature files"
      + (code.Count == 0 ? "" : $" and {string.Join(", ", code)}")
      + "; the hidden ones graded this run (REQ-qj87).";
  }

  private static string Name(string fileName) => Path.GetFileName(fileName.Replace('\\', '/'));

  private static string Stem(string fileName) => Path.GetFileNameWithoutExtension(Name(fileName));

  /// <summary>The stored steps when they were written for the draft's current hidden scenarios; else <c>null</c>.</summary>
  public static Domain.AcceptanceSteps? Current(Domain.Refinement refinement) =>
    refinement.AcceptanceSteps is { } steps && steps.ScenariosHash == ScenarioChecks.Hash(refinement.HiddenScenarios) ? steps : null;
}
