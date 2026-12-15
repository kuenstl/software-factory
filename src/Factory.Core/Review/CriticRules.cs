using System.Text;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Guard;

namespace Factory.Core.Review;

/// <summary>Where a finding of a critic round goes (REQ-mj26 AC3).</summary>
public enum CriticRoute
{
  /// <summary>Back to the implementer in a fix round.</summary>
  Fix,

  /// <summary>To a person: only a person can decide it.</summary>
  Escalate,

  /// <summary>Neither: an info or a low-confidence finding reaches the review board as any finding.</summary>
  Note,
}

/// <summary>A finding the critics kept on one file of a patch.</summary>
public sealed record CriticFinding(string FilePath, ProposedFinding Finding);

/// <summary>A routed finding: where it goes and, when it goes to a person, why.</summary>
public sealed record RoutedFinding(CriticFinding Finding, CriticRoute Route, string? Why);

/// <summary>
/// The rules of the critic rounds before the pull request (REQ-mj26, ADR-z93g): which finding the implementer fixes,
/// which one a person decides, and which change of a round a person must see. Pure.
/// </summary>
public static class CriticRules
{
  /// <summary>The most fix rounds a run type may ask for (REQ-mj26 AC1).</summary>
  public const int MaxRounds = 3;

  /// <summary>The outcome of round 0, the critics' first review (REQ-mj26 AC8).</summary>
  public const string Reviewed = "reviewed";

  /// <summary>The outcome of a kept round that changed nothing a person must see.</summary>
  public const string Fixed = "fixed";

  /// <summary>The outcome of a round whose patch was the one it started from.</summary>
  public const string Unchanged = "changed nothing";

  /// <summary>The outcome of a round that failed; its reason follows.</summary>
  public const string Discarded = "discarded: ";

  /// <summary>Outcome prefix of a review the critics could not finish; the verified patch goes on unchanged.</summary>
  public const string NotReviewed = "not reviewed: ";

  /// <summary>Whether the critics reviewed the patch a round ended with: not after a round that changed nothing or was discarded.</summary>
  public static bool WasReviewed(CriticRound round) =>
    round.Outcome != Unchanged && !round.Outcome.StartsWith(Discarded, StringComparison.Ordinal) && !round.Outcome.StartsWith(NotReviewed, StringComparison.Ordinal);

  /// <summary>Why a finding in a high-tier zone goes to a person; the zone's reason follows.</summary>
  public const string HighRiskZone = "in a high-risk zone";

  /// <summary>Why a spec deviation goes to a person.</summary>
  public const string AboutSpec = "about the spec or intent, not the code";

  /// <summary>Routes one finding (REQ-mj26 AC3): a high-tier zone or the spec go to a person, minor-or-worse with medium-or-better confidence to a fix round.</summary>
  public static RoutedFinding Route(CriticFinding finding, IReadOnlyList<RiskZone> zones)
  {
    // The zone, not a tier the reviewer raised: the reviewer's input is written by an agent (ADR-0018).
    if (ReviewRules.ZoneOf(finding.FilePath, zones) is { Tier: ZoneTier.High } zone)
    {
      return new RoutedFinding(finding, CriticRoute.Escalate, $"{HighRiskZone}: {zone.Reason}");
    }

    if (finding.Finding.Category == ReviewCategories.SpecDeviation)
    {
      return new RoutedFinding(finding, CriticRoute.Escalate, AboutSpec);
    }

    return finding.Finding.Severity >= FindingSeverity.Minor && finding.Finding.Confidence >= FindingConfidence.Medium
      ? new RoutedFinding(finding, CriticRoute.Fix, null)
      : new RoutedFinding(finding, CriticRoute.Note, null);
  }

  /// <summary>Why a finding goes to a person after a round that changed nothing (REQ-mj26 AC6).</summary>
  public static string LeftUnchanged(int round) => $"the implementer left it unchanged in round {round}";

  /// <summary>Why a finding goes to a person when the rounds are used up (REQ-mj26 AC6).</summary>
  public static string StillReported(int rounds) => $"still reported after {rounds} round{(rounds == 1 ? "" : "s")}";

  /// <summary>Why the findings sent to the last round go to a person when the critics' review after it failed (REQ-mj26 AC5).</summary>
  public static string ReviewFailed(int round) => $"the critics could not review after round {round}";

  /// <summary>Why the findings of a discarded round go to a person (REQ-mj26 AC5).</summary>
  public static string RoundFailed(int round, string why) => $"round {round} failed: {why}";

  /// <summary>
  /// What a person must see in a round's change (REQ-mj26 AC7): the round's patch against the patch before it removes or
  /// changes a line of a test file, or a public or protected C# declaration. Both patches are against the base commit.
  /// </summary>
  /// <returns>One reason per kind of change, empty when the round only added.</returns>
  public static IReadOnlyList<string> ChangeEscalations(int round, string before, string after)
  {
    var earlier = UnifiedDiff.Parse(before).GroupBy(f => f.Path, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
    var later = UnifiedDiff.Parse(after);
    var tests = new List<string>();
    var declarations = new List<string>();
    foreach (var file in later)
    {
      var previous = earlier.GetValueOrDefault(file.Path) ?? [];
      // Lines of the base the round removes that the patch before kept, and lines the patch before added that the round drops.
      var taken = Without(file.Removed, previous.SelectMany(f => f.Removed)).Concat(Without(previous.SelectMany(f => f.Added), file.Added)).ToList();
      if (taken.Count == 0)
      {
        continue;
      }

      if (PatchGuard.IsTestFile(file.Path))
      {
        tests.Add(file.Path);
      }
      else if (file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
      {
        declarations.AddRange(taken.Select(l => l.Trim()).Where(IsDeclaration));
      }
    }

    // A file the patch before changed and the round no longer changes was put back: every line it took is taken.
    foreach (var (path, files) in earlier.Where(e => !later.Any(f => f.Path == e.Key)))
    {
      var taken = files.SelectMany(f => f.Added).Concat(files.SelectMany(f => f.Removed)).ToList();
      if (taken.Count > 0 && PatchGuard.IsTestFile(path))
      {
        tests.Add(path);
      }
      else if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
      {
        declarations.AddRange(files.SelectMany(f => f.Added).Select(l => l.Trim()).Where(IsDeclaration));
      }
    }

    var reasons = new List<string>();
    if (tests.Count > 0)
    {
      reasons.Add($"round {round} changed tests: {string.Join(", ", tests.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))}");
    }

    if (declarations.Count > 0)
    {
      reasons.Add($"round {round} changed a public API: {string.Join("; ", declarations.Distinct(StringComparer.Ordinal))}");
    }

    return reasons;
  }

  /// <summary>Whether an escalation is about a finding (REQ-mj26 AC9): same file and category, within the agreement distance.</summary>
  public static bool Matches(Escalation escalation, string filePath, int line, string category) =>
    escalation.FilePath.Length > 0
    && escalation.FilePath == filePath
    && escalation.Category == category
    && Math.Abs(escalation.Line - line) <= ReviewRules.AgreementDistance;

  /// <summary>The findings as a round's <c>findings.md</c> gives them (REQ-mj26 AC4): one bullet each.</summary>
  public static string Markdown(IEnumerable<CriticFinding> findings)
  {
    var text = new StringBuilder();
    foreach (var finding in findings.OrderBy(f => f.FilePath, StringComparer.Ordinal).ThenBy(f => f.Finding.Line))
    {
      text.Append("- `").Append(finding.FilePath).Append("` line ").Append(finding.Finding.Line)
        .Append(": ").Append(finding.Finding.Severity).Append(", ").Append(finding.Finding.Category)
        .Append(": ").Append(finding.Finding.Reason.ReplaceLineEndings(" ")).Append('\n');
    }

    return text.ToString();
  }

  /// <summary>An escalation of one finding.</summary>
  public static Escalation EscalationOf(CriticFinding finding, string why) => new()
  {
    FilePath = finding.FilePath,
    Line = finding.Finding.Line,
    Category = finding.Finding.Category,
    Finding = finding.Finding.Reason,
    Why = why,
  };

  /// <summary>An escalation of the run as a whole, such as a round that changed tests.</summary>
  public static Escalation EscalationOfRun(string why) => new() { Why = why };

  private static bool IsDeclaration(string line) =>
    line.StartsWith("public ", StringComparison.Ordinal) || line.StartsWith("protected ", StringComparison.Ordinal);

  // The lines of a that b does not have, counting repeated lines.
  private static IEnumerable<string> Without(IEnumerable<string> a, IEnumerable<string> b)
  {
    var left = b.GroupBy(l => l, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
    foreach (var line in a)
    {
      if (left.TryGetValue(line, out var count) && count > 0)
      {
        left[line] = count - 1;
      }
      else
      {
        yield return line;
      }
    }
  }
}
