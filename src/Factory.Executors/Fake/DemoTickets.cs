namespace Factory.Executors.Fake;

/// <summary>
/// The demo tickets' keys the canned agents and results are written for. With the demo tickets as GitHub
/// issues (REQ-039) <c>thermostat-101</c> is the same ticket as <c>ACME-101</c>, so it gets the same answers.
/// </summary>
public static class DemoTickets
{
  /// <summary>The key prefix of the demo tickets as GitHub issues: the demo repository's name.</summary>
  public const string GitHubPrefix = "thermostat-";

  /// <summary>The curated key of <paramref name="key"/>: <c>ACME-&lt;n&gt;</c> for <c>thermostat-&lt;n&gt;</c>, else the key itself.</summary>
  public static string Curated(string key) =>
    key.StartsWith(GitHubPrefix, StringComparison.Ordinal) ? "ACME-" + key[GitHubPrefix.Length..] : key;
}
