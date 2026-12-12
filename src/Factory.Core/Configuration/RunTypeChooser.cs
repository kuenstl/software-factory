namespace Factory.Core.Configuration;

/// <summary>
/// Picks the run type of a ticket from its Jira issue type (REQ-010 AC10, ADR-0051): the run type
/// whose <c>issueTypes</c> name it, ignoring case; else <c>defaultRunType</c>; else the first run type
/// that starts from a plan. Pure, so a plan and the page show the same choice every time.
/// </summary>
public static class RunTypeChooser
{
  /// <summary>The run type for <paramref name="issueType"/>; <c>null</c> when no run type starts from a plan.</summary>
  public static string? For(string? issueType, FactoryConfig config)
  {
    var planned = Planned(config).ToList();
    if (!string.IsNullOrWhiteSpace(issueType)
        && planned.FirstOrDefault(t => t.IssueTypeNames.Any(i => string.Equals(i.Trim(), issueType.Trim(), StringComparison.OrdinalIgnoreCase))) is { } listed)
    {
      return listed.Name;
    }

    if (config.DefaultRunType is { } fallback && planned.Any(t => t.Name == fallback))
    {
      return fallback;
    }

    return planned.FirstOrDefault()?.Name;
  }

  /// <summary>
  /// Run types a plan can start, in the order of <c>run-types.yaml</c>: every one but autonomy report and the
  /// review fix run type, which only the review board starts (REQ-nj7d AC1).
  /// </summary>
  public static IEnumerable<RunTypeConfig> Planned(FactoryConfig config) =>
    config.RunTypes.Values.Where(t => t.Autonomy != Autonomy.Report && t.Name != config.ReviewFixRunType);
}
