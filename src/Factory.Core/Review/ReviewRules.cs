using System.Text.RegularExpressions;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Guard;

namespace Factory.Core.Review;

/// <summary>A hunk's tier and where it came from.</summary>
/// <param name="Source">e.g. <c>zone: Production code</c>, <c>reviewer</c>, <c>size</c>.</param>
public sealed record TierDecision(RiskTier Tier, string Source);

/// <summary>The rules of the risk-based review (REQ-007 business rules). Pure.</summary>
public static partial class ReviewRules
{
  public const int LargeHunk = 40;
  public const int AgreementDistance = 2;

  /// <summary>The source of a tier the reviewer raised above its zone, followed by the zone's reason.</summary>
  public const string RaisedPrefix = "reviewer above zone: ";

  /// <summary>The first matching zone sets the least tier, which the reviewer may raise; without a zone the reviewer, then the size.</summary>
  public static TierDecision Tier(string path, IReadOnlyList<RiskZone> zones, RiskTier? reviewer, int changedLines)
  {
    // A zone is the least a hunk gets: the reviewer (whose input an agent wrote) may raise it, never lower it (ADR-0018).
    var zone = ZoneOf(path, zones);
    if (zone is not null)
    {
      var floor = ToRisk(zone.Tier);
      return reviewer is { } raised && raised > floor
        ? new TierDecision(raised, $"{RaisedPrefix}{zone.Reason}")
        : new TierDecision(floor, $"zone: {zone.Reason}");
    }

    return reviewer is { } tier
      ? new TierDecision(tier, "reviewer")
      : new TierDecision(changedLines > LargeHunk ? RiskTier.Medium : RiskTier.Low, "size");
  }

  public static RiskZone? ZoneOf(string path, IReadOnlyList<RiskZone> zones) =>
    zones.FirstOrDefault(z => z.Paths.Any(p => PathGlob.IsMatch(p, path)));

  public static RiskTier ToRisk(ZoneTier tier) => tier switch
  {
    ZoneTier.High => RiskTier.High,
    ZoneTier.Medium => RiskTier.Medium,
    _ => RiskTier.Low,
  };

  /// <summary>Change size and test changes, shown with each hunk.</summary>
  public static IReadOnlyList<string> Signals(DiffHunk hunk, IEnumerable<string> pathsInPullRequest)
  {
    var signals = new List<string> { hunk.ChangedLines == 1 ? "1 changed line" : $"{hunk.ChangedLines} changed lines" };
    if (PatchGuard.IsTestFile(hunk.FilePath))
    {
      signals.Add("changes tests");
    }
    else if (!pathsInPullRequest.Any(PatchGuard.IsTestFile))
    {
      signals.Add("no test changed in this pull request");
    }

    if (hunk.ChangedLines > LargeHunk)
    {
      signals.Add("large hunk");
    }

    return signals;
  }

  /// <summary>
  /// Findings both passes report on the same file within <see cref="AgreementDistance"/> lines.
  /// The kept one has the lower severity, the lower confidence and the first pass's reason.
  /// </summary>
  public static (IReadOnlyList<ProposedFinding> Kept, int Dropped) Agree(IReadOnlyList<ProposedFinding> first, IReadOnlyList<ProposedFinding> second)
  {
    var unmatched = second.ToList();
    var kept = new List<ProposedFinding>();
    foreach (var finding in first.OrderBy(f => f.Line))
    {
      var match = unmatched.Where(s => Math.Abs(s.Line - finding.Line) <= AgreementDistance).OrderBy(s => Math.Abs(s.Line - finding.Line)).FirstOrDefault();
      if (match is null)
      {
        continue;
      }

      unmatched.Remove(match);
      kept.Add(finding with
      {
        Severity = (FindingSeverity)Math.Min((int)finding.Severity, (int)match.Severity),
        Confidence = (FindingConfidence)Math.Min((int)finding.Confidence, (int)match.Confidence),
      });
    }

    return (kept, first.Count + second.Count - 2 * kept.Count);
  }

  /// <summary>
  /// The rule section of the spec that shares the most words with the hunk and its
  /// context; the whole Rules section when none does (REQ-007 AC9).
  /// </summary>
  public static string SpecSection(string spec, string hunkAndContext)
  {
    var words = Words(hunkAndContext);
    var sections = Sections(spec, "### ");
    var best = sections
      .Select(s => (Section: s, Score: Words(s).Count(words.Contains)))
      .Where(x => x.Score > 0)
      .OrderByDescending(x => x.Score)
      .Select(x => x.Section)
      .FirstOrDefault();
    return best ?? Sections(spec, "## ").FirstOrDefault(s => s.StartsWith("## Rules", StringComparison.Ordinal)) ?? spec;
  }

  /// <summary>Lower-case words of 4 or more letters, with identifiers split at capitals (EffectiveTarget → effective, target).</summary>
  public static HashSet<string> Words(string text) =>
    Word().Matches(CamelBoundary().Replace(text, " ")).Select(m => m.Value.ToLowerInvariant()).Where(w => w.Length >= 4 && !Stop.Contains(w)).ToHashSet();

  private static readonly HashSet<string> Stop = ["given", "when", "then", "rule", "with", "that", "this", "public", "private", "static", "readonly", "return", "summary", "void", "double", "const"];

  private static List<string> Sections(string markdown, string prefix)
  {
    var sections = new List<string>();
    var current = (System.Text.StringBuilder?)null;
    foreach (var line in markdown.Replace("\r", "").Split('\n'))
    {
      var heading = line.StartsWith('#') ? line.TakeWhile(c => c == '#').Count() : 0;
      if (line.StartsWith(prefix, StringComparison.Ordinal))
      {
        if (current is not null)
        {
          sections.Add(current.ToString().TrimEnd());
        }

        current = new System.Text.StringBuilder();
      }
      else if (heading > 0 && heading < prefix.Trim().Length && current is not null)
      {
        sections.Add(current.ToString().TrimEnd());
        current = null;
      }

      current?.AppendLine(line);
    }

    if (current is not null)
    {
      sections.Add(current.ToString().TrimEnd());
    }

    return sections;
  }

  [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])")]
  private static partial Regex CamelBoundary();

  [GeneratedRegex(@"[A-Za-zÄÖÜäöüß]+")]
  private static partial Regex Word();
}
