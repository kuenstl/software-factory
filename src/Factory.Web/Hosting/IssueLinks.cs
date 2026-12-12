namespace Factory.Web.Hosting;

/// <summary>
/// Where an issue of the configured tracker is shown in a browser (REQ-002 AC28): Jira's
/// <c>/browse/KEY</c> page or the GitHub issue's page. Demo mode's in-memory tracker has no such
/// page, so <see cref="None"/> answers <c>null</c> and the UI shows the key without a link.
/// </summary>
public sealed class IssueLinks(Func<string, Uri?> page)
{
  /// <summary>No tracker page: demo mode.</summary>
  public static readonly IssueLinks None = new(_ => null);

  /// <summary>The issue's page in the tracker, or <c>null</c> when there is none (no key, demo mode).</summary>
  public Uri? For(string key) => string.IsNullOrWhiteSpace(key) ? null : page(key);
}
