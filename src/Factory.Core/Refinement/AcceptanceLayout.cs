using System.Text.RegularExpressions;

namespace Factory.Core.Refinement;

/// <summary>
/// Where a draft's generated step definitions go, and in which Reqnroll project its hidden scenarios run
/// (REQ-qj87 AC2, ADR-phw6). Paths are repository-relative with forward slashes.
/// </summary>
/// <param name="Project">The test project's folder.</param>
/// <param name="Steps">Its folder of step definitions; verification puts it back to the base commit first (ADR-0085).</param>
/// <param name="StepsFile">The file the generated steps go to.</param>
/// <param name="ClassName">The <c>[Binding]</c> class in it.</param>
/// <param name="GenerateProject">True when the factory generates the test project: the repository has no Reqnroll project.</param>
/// <param name="ProjectFile">The project file the factory generates when <see cref="GenerateProject"/>.</param>
public sealed partial record AcceptanceLayout(string Project, string Steps, string StepsFile, string ClassName, bool GenerateProject, string ProjectFile)
{
  /// <summary>
  /// True in the factory's own project: the repository's own step definitions are not there, so the writer defines every
  /// step; false in the repository's project, where it defines only what is not bound yet.
  /// </summary>
  public bool FactoryOwned { get; init; }

  /// <summary>
  /// The configured project when it references Reqnroll; else the factory's project, as an earlier pull request added it
  /// or generated now.
  /// </summary>
  /// <param name="name">What the file is named after: the ticket key, or for a new feature without one its refinement.</param>
  public static AcceptanceLayout For(ScenarioOptions options, bool projectHasReqnroll, bool factoryProjectHasReqnroll, string name)
  {
    var className = ClassNameFor(name);
    if (projectHasReqnroll)
    {
      var steps = Clean(options.Steps);
      return new(Clean(options.Project), steps, $"{steps}/Generated/{className}.cs", className, false, "");
    }

    var project = Clean(options.FactoryProject);
    var folder = $"{project}/Steps";
    var projectName = project[(project.LastIndexOf('/') + 1)..];
    return new(project, folder, $"{folder}/Generated/{className}.cs", className, !factoryProjectHasReqnroll, $"{project}/{projectName}.csproj") { FactoryOwned = true };
  }

  /// <summary>
  /// Whether the step writer may return a file at <paramref name="path"/> besides its generated one (REQ-qj87 AC21): a C#
  /// file in the step folder, not the generated file itself, without <c>..</c>.
  /// </summary>
  public bool HoldsStepFile(string path)
  {
    var clean = path.Replace('\\', '/');
    return clean.StartsWith(Steps + "/", StringComparison.Ordinal)
      && clean.EndsWith(".cs", StringComparison.Ordinal)
      && clean != StepsFile
      && !clean.Split('/').Any(p => p is ".." or "." or "");
  }

  /// <summary><c>ACME-104</c> becomes <c>ACME104Steps</c>: a C# identifier.</summary>
  public static string ClassNameFor(string name)
  {
    var letters = NotIdentifier().Replace(name, "");
    return (letters.Length == 0 || char.IsDigit(letters[0]) ? "Scenario" + letters : letters) + "Steps";
  }

  private static string Clean(string path) => path.Replace('\\', '/').Trim('/');

  [GeneratedRegex("[^A-Za-z0-9_]")]
  private static partial Regex NotIdentifier();
}

/// <summary>The code seam: signatures of new code the generated steps call (REQ-qj87 AC4).</summary>
public static partial class CodeSeam
{
  /// <summary>The member names in the signatures, <c>Thermostat.Boost(TimeOnly at)</c> gives <c>Boost</c>.</summary>
  public static IReadOnlyList<string> Members(IEnumerable<string> signatures) =>
    signatures.Select(s => Member().Match(s)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct().ToList();

  /// <summary>
  /// The types the signatures add members to or are constructors of (REQ-qj87 AC14): <c>Thermostat.Boost(TimeOnly at)</c>
  /// and <c>Thermostat(double target, TimeOnly until)</c> give <c>Thermostat</c>.
  /// </summary>
  public static IReadOnlyList<string> Types(IEnumerable<string> signatures) =>
    signatures.SelectMany(s => new[] { DeclaringType().Match(s), Constructor().Match(s) })
      .Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct().ToList();

  /// <summary>
  /// The signatures that add to a type of the test project (REQ-qj87 AC20): code the agent's change cannot keep, as
  /// verification puts the step folder back to the base commit.
  /// </summary>
  /// <param name="testTypes">The types the test project declares, at the base commit or in the stored files.</param>
  public static IReadOnlyList<string> InTestCode(IEnumerable<string> signatures, IReadOnlySet<string> testTypes) =>
    signatures.Where(s => Types([s]).Any(testTypes.Contains)).ToList();

  // The last identifier before the parameter list, or the last one of a property or type.
  [GeneratedRegex(@"(\w+)\s*(?:<[^>]*>)?\s*(?:\(|$|\s*\{)")]
  private static partial Regex Member();

  // The type before the member: Thermostat in "void Thermostat.Boost(TimeOnly at)".
  [GeneratedRegex(@"(\w+)\.\w+\s*(?:<[^>]*>)?\s*(?:\(|$|\s*\{)")]
  private static partial Regex DeclaringType();

  // A constructor: a name right before the parameter list, with no return type or declaring type before it.
  [GeneratedRegex(@"^\s*(?:public\s+)?([A-Z]\w*)\s*\(")]
  private static partial Regex Constructor();
}
