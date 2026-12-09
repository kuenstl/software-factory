namespace Factory.Web.Hosting;

/// <summary>
/// Settings that were renamed to vendor-neutral names (REQ-032 AC7, ADR-0035). The orchestrator refuses
/// to start while an old one is still set, so a renamed setting is never silently ignored.
/// </summary>
public static class RenamedSettings
{
  /// <summary>Old key → new key.</summary>
  public static readonly IReadOnlyDictionary<string, string> Keys = new Dictionary<string, string>
  {
    ["Factory:BitbucketProjectKey"] = "Factory:Repository:Owner",
    ["Factory:BitbucketRepositorySlug"] = "Factory:Repository:Name",
    ["Factory:Executors:TeamCity"] = "Factory:Executors:BuildAgent",
  };

  /// <exception cref="InvalidOperationException">An old key is set; the message names the new one.</exception>
  public static void Check(IConfiguration configuration)
  {
    var old = Keys.Where(k => configuration.GetSection(k.Key).Exists()).ToList();
    if (old.Count > 0)
    {
      throw new InvalidOperationException("Renamed settings: " + string.Join("; ", old.Select(k => $"{k.Key} is now {k.Value}")));
    }
  }
}
