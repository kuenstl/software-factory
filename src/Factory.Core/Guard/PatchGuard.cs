using System.Text.RegularExpressions;
using Factory.Core.Configuration;

namespace Factory.Core.Guard;

/// <summary>Reject: not pushed, run Rejected. Flag: pushed and shown (REQ-012 AC5).</summary>
public enum GuardSeverity
{
  Flag,
  Reject,
}

public sealed record GuardFinding(GuardSeverity Severity, string Reason)
{
  public override string ToString() => $"{Severity.ToString().ToLowerInvariant()}: {Reason}";
}

public sealed record GuardResult(IReadOnlyList<GuardFinding> Findings)
{
  public bool Rejected => Findings.Any(f => f.Severity == GuardSeverity.Reject);
}

/// <summary>
/// Checks a patch before anything is pushed (REQ-012): protected paths, weakened
/// or skipped tests, size. Pure; reads only the diff.
/// </summary>
public static partial class PatchGuard
{
  /// <param name="acceptancePaths">
  /// The paths that grade the run (REQ-qj87 AC9): files, or folders ending in <c>/</c>. A patch that changes one is
  /// rejected, as the agent must not grade itself.
  /// </param>
  /// <param name="restoredFolders">
  /// The step folders verification puts back to the base commit before the hidden scenarios run (REQ-qj87 AC23), each
  /// ending in <c>/</c>. A change there is flagged: the hidden scenarios do not see it.
  /// </param>
  public static GuardResult Check(string patch, RunTypeConfig runType, IReadOnlyCollection<string>? acceptancePaths = null, IReadOnlyCollection<string>? restoredFolders = null)
  {
    var findings = new List<GuardFinding>();
    var diff = UnifiedDiff.Read(patch);
    var files = diff.Files;

    // What the guard cannot read it cannot check, but git apply might still apply it (REQ-012 AC8).
    findings.AddRange(diff.Problems.Select(p => new GuardFinding(GuardSeverity.Reject, p)));

    foreach (var file in files)
    {
      foreach (var path in new[] { file.OldPath, file.NewPath }.OfType<string>().Distinct())
      {
        if (ProtectedPaths.Hit(path, runType.ProtectedPaths) is { } hit)
        {
          findings.Add(new(GuardSeverity.Reject, $"changes {path}, which is under the protected path {hit}"));
        }

        if (acceptancePaths?.FirstOrDefault(a => a.EndsWith('/') ? path.StartsWith(a, StringComparison.Ordinal) : path == a) is { } graded)
        {
          findings.Add(new(GuardSeverity.Reject, $"changes {path}, which grades the run ({graded}); the factory writes it (REQ-qj87)"));
        }
        else if (restoredFolders?.FirstOrDefault(f => path.StartsWith(f, StringComparison.Ordinal)) is { } restored)
        {
          findings.Add(new(GuardSeverity.Flag, $"changes {path} in {restored}, which verification puts back to the base commit; the hidden scenarios do not see the change (REQ-qj87)"));
        }

        if (ProtectedPaths.IsGitMetadata(path))
        {
          findings.Add(new(GuardSeverity.Reject, $"changes {path}, which is git metadata"));
        }
      }

      if (file.Binary)
      {
        findings.Add(new(GuardSeverity.Reject, $"changes {file.Path} as a binary patch, which the guard cannot check"));
      }

      if (file.Modes?.FirstOrDefault(m => m is SymbolicLink or Submodule) is { } mode)
      {
        findings.Add(new(GuardSeverity.Reject, $"makes {file.Path} a {(mode == SymbolicLink ? "symbolic link" : "submodule")}"));
      }

      if (IsBuildFile(file.Path) && file.Added.FirstOrDefault(l => TestSwitch().IsMatch(l)) is { } line)
      {
        // A build setting can skip tests without touching a test file (ADR-0018).
        findings.Add(new(GuardSeverity.Reject, $"changes which tests run in {file.Path}: {Shorten(line.Trim())}"));
      }
      else if (IsBuildFile(file.Path) && file.Added.Any(l => BuildCommand().IsMatch(l)))
      {
        findings.Add(new(GuardSeverity.Flag, $"adds a build step that runs a command in {file.Path}"));
      }

      if (file.OldPath is { } oldPath && IsTestFile(oldPath) && file.NewPath is { } newPath && file.IsRenamed && !IsTestFile(newPath))
      {
        findings.Add(new(GuardSeverity.Reject, $"moves the test file {oldPath} to {newPath}, which is not a test file"));
        continue;
      }

      if (!IsTestFile(file.Path))
      {
        continue;
      }

      if (file.IsDeleted)
      {
        findings.Add(new(GuardSeverity.Reject, $"deletes the test file {file.OldPath}"));
        continue;
      }

      if (file.Added.Any(l => SkipOrIgnore().IsMatch(l)))
      {
        findings.Add(new(GuardSeverity.Reject, $"adds a skip or ignore in {file.Path}"));
      }

      if (file.Added.Any(l => Wait().IsMatch(l)))
      {
        findings.Add(new(GuardSeverity.Flag, $"adds a wait in {file.Path}"));
      }

      var removedAsserts = file.Removed.Count(IsAssertion);
      var addedAsserts = file.Added.Count(IsAssertion);
      if (removedAsserts > addedAsserts)
      {
        findings.Add(new(GuardSeverity.Reject, $"removes {removedAsserts - addedAsserts} assertion line(s) from {file.Path}"));
      }
      else if (removedAsserts > 0)
      {
        findings.Add(new(GuardSeverity.Flag, $"changes {removedAsserts} existing assertion line(s) in {file.Path}"));
      }
    }

    if (runType.Autonomy == Autonomy.Report && files.Count > 0)
    {
      findings.Add(new(GuardSeverity.Reject, $"changes {files.Count} file(s), but {runType.Name} runs at autonomy report, which allows no changes"));
    }

    var changed = files.Sum(f => f.Added.Count + f.Removed.Count);
    if (changed > runType.MaxPatchLines)
    {
      findings.Add(new(GuardSeverity.Reject, $"changes {changed} lines; the limit for {runType.Name} is {runType.MaxPatchLines}"));
    }

    return new GuardResult(findings);
  }

  /// <summary>Git's file mode of a symbolic link.</summary>
  public const string SymbolicLink = "120000";

  /// <summary>Git's file mode of a submodule (a gitlink).</summary>
  public const string Submodule = "160000";

  /// <summary>A path with a test(s) folder, or a file named *Test, *Tests, *Spec or *.feature (REQ-012 business rule).</summary>
  public static bool IsTestFile(string path)
  {
    var parts = path.Replace('\\', '/').Split('/');
    var name = System.IO.Path.GetFileNameWithoutExtension(parts[^1]);
    return parts[..^1].Any(p => p.Equals("test", StringComparison.OrdinalIgnoreCase) || p.Equals("tests", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase))
      || name.EndsWith("Test", StringComparison.OrdinalIgnoreCase)
      || name.EndsWith("Tests", StringComparison.OrdinalIgnoreCase)
      || name.EndsWith("Spec", StringComparison.OrdinalIgnoreCase)
      || parts[^1].EndsWith(".feature", StringComparison.OrdinalIgnoreCase);
  }

  /// <summary>An MSBuild or test-run settings file: <c>*.csproj</c>, <c>*.props</c>, <c>*.targets</c>, <c>*.runsettings</c>, ...</summary>
  public static bool IsBuildFile(string path) =>
    BuildFileExtensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

  private static readonly string[] BuildFileExtensions = [".csproj", ".fsproj", ".vbproj", ".proj", ".props", ".targets", ".runsettings", ".rsp"];

  private static bool IsAssertion(string line) => Assertion().IsMatch(line);

  private static string Shorten(string line) => line.Length <= 80 ? line : line[..80] + "…";

  // Settings that decide which tests are built or run (MSBuild and VSTest).
  [GeneratedRegex(@"IsTestProject|TestCaseFilter|RunSettingsFilePath|VSTest\w*|<Compile\s+Remove", RegexOptions.IgnoreCase)]
  private static partial Regex TestSwitch();

  // MSBuild elements that run a command at build time.
  [GeneratedRegex(@"<Exec\b|<Target\b|<UsingTask\b", RegexOptions.IgnoreCase)]
  private static partial Regex BuildCommand();

  [GeneratedRegex(@"Skip\s*=|\[Ignore|\[Skip|\.Skip\(|@Ignore|@Disabled", RegexOptions.IgnoreCase)]
  private static partial Regex SkipOrIgnore();

  // A wait in a test (REQ-012 AC10): it hides a race instead of testing it.
  [GeneratedRegex(@"Thread\.Sleep\(|Task\.Delay\(|\bsleep\(|setTimeout\(|time\.sleep\(")]
  private static partial Regex Wait();

  [GeneratedRegex(@"Assert\.|\.Should|Expect\(|Verify\(|\bassert\b")]
  private static partial Regex Assertion();
}
