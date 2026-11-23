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
  public static GuardResult Check(string patch, RunTypeConfig runType)
  {
    var findings = new List<GuardFinding>();
    var files = UnifiedDiff.Parse(patch);

    foreach (var file in files)
    {
      foreach (var path in new[] { file.OldPath, file.NewPath }.OfType<string>().Distinct())
      {
        var hit = runType.ProtectedPaths.FirstOrDefault(p => IsUnder(path, p));
        if (hit is not null)
        {
          findings.Add(new(GuardSeverity.Reject, $"changes {path}, which is under the protected path {hit}"));
        }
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

    var changed = files.Sum(f => f.Added.Count + f.Removed.Count);
    if (changed > runType.MaxPatchLines)
    {
      findings.Add(new(GuardSeverity.Reject, $"changes {changed} lines; the limit for {runType.Name} is {runType.MaxPatchLines}"));
    }

    return new GuardResult(findings);
  }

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

  private static bool IsAssertion(string line) => Assertion().IsMatch(line);

  private static bool IsUnder(string path, string protectedPath) =>
    protectedPath.EndsWith('/')
      ? path.StartsWith(protectedPath, StringComparison.Ordinal) || path.Contains("/" + protectedPath, StringComparison.Ordinal)
      : path == protectedPath || path.EndsWith("/" + protectedPath, StringComparison.Ordinal); // e.g. AGENTS.md in any folder

  [GeneratedRegex(@"Skip\s*=|\[Ignore|\[Skip|\.Skip\(|@Ignore|@Disabled", RegexOptions.IgnoreCase)]
  private static partial Regex SkipOrIgnore();

  [GeneratedRegex(@"Assert\.|\.Should|Expect\(|Verify\(|\bassert\b")]
  private static partial Regex Assertion();
}
