using System.Globalization;
using System.Text.RegularExpressions;
using Factory.Core.Domain;
using Factory.Core.Review;

namespace Factory.Executors.Fake;

/// <summary>
/// The reviewer of demo mode (REQ-007): fixed checks for the thermostat that use
/// only what a fresh reviewer session gets, the hunk, its context and the spec
/// section. It finds a night end earlier than the spec, a missing test for the
/// spec's last night minute, and (first pass only) a remark on the setback
/// constant, which the two-pass agreement then drops.
/// </summary>
public sealed partial class DemoHunkReviewer : IHunkReviewer
{
  public Task<HunkReview> ReviewAsync(HunkReviewRequest request, CancellationToken ct = default)
  {
    var added = AddedLines(request.Hunk);
    var morning = MorningTimes(request.SpecSection);
    var findings = new List<ProposedFinding>();

    foreach (var (line, text) in added)
    {
      if (NightEnd().Match(text) is { Success: true } end)
      {
        var ends = new TimeOnly(int.Parse(end.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(end.Groups[2].Value, CultureInfo.InvariantCulture));
        var late = morning.Where(t => t >= ends).Order().LastOrDefault();
        if (late != default)
        {
          findings.Add(new(line, FindingSeverity.Major, $"Night mode ends at {ends:HH\\:mm}, but the spec still lowers the target at {late:HH\\:mm}.", ReviewCategories.SpecDeviation));
        }
      }

      if (request.Pass == 1 && SetbackConstant().IsMatch(text))
      {
        findings.Add(new(line, FindingSeverity.Info, "The setback is a constant; the team may want it as a setting.", ReviewCategories.BugRisk));
      }
    }

    var nightTest = added.FirstOrDefault(a => a.Text.Contains("WhenItIsNight", StringComparison.Ordinal));
    if (nightTest.Text is not null)
    {
      var tested = added.Select(a => InlineTime().Match(a.Text)).Where(m => m.Success)
        .Select(m => new TimeOnly(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))).ToHashSet();
      foreach (var time in morning.Where(t => !tested.Contains(t)))
      {
        var theory = added.LastOrDefault(a => a.Line < nightTest.Line && a.Text.Contains("[Theory]", StringComparison.Ordinal));
        findings.Add(new(theory.Text is null ? nightTest.Line : theory.Line, FindingSeverity.Minor, $"No test for {time:HH\\:mm}, the last night time the spec gives.", ReviewCategories.MissingTests, FindingConfidence.Medium));
      }
    }

    var tier = findings.Count == 0 ? RiskTier.Low
      : findings.Any(f => f.Severity >= FindingSeverity.Major) ? RiskTier.High
      : findings.Any(f => f.Severity == FindingSeverity.Minor) ? RiskTier.Medium
      : RiskTier.Low;
    return Task.FromResult(new HunkReview(tier, findings.Select(f => f.Category).Distinct().ToList(), findings));
  }

  /// <summary>Added lines of a hunk with their new line numbers.</summary>
  internal static List<(int Line, string Text)> AddedLines(string hunk)
  {
    var result = new List<(int, string)>();
    var lines = hunk.Replace("\r", "").Split('\n');
    var header = Header().Match(lines[0]);
    var number = header.Success ? int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
    foreach (var line in lines.Skip(1))
    {
      if (line.StartsWith('+'))
      {
        result.Add((number++, line[1..]));
      }
      else if (!line.StartsWith('-'))
      {
        number++;
      }
    }

    return result;
  }

  // Times before noon in the spec section, e.g. "05:59": the end of the night.
  private static List<TimeOnly> MorningTimes(string spec) => SpecTime().Matches(spec)
    .Select(m => new TimeOnly(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))
    .Where(t => t.Hour < 12)
    .Distinct()
    .ToList();

  [GeneratedRegex(@"^@@ -\d+(?:,\d+)? \+(\d+)")]
  private static partial Regex Header();

  [GeneratedRegex(@"NightEnd\s*=\s*new(?:\s*TimeOnly)?\((\d+),\s*(\d+)\)")]
  private static partial Regex NightEnd();

  [GeneratedRegex(@"const double \w*Setback\w* = ")]
  private static partial Regex SetbackConstant();

  [GeneratedRegex(@"InlineData\((\d+),\s*(\d+)\)")]
  private static partial Regex InlineTime();

  [GeneratedRegex(@"\b([01]\d|2[0-3]):([0-5]\d)\b")]
  private static partial Regex SpecTime();
}
