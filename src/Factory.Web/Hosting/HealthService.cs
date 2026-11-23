using Factory.Connectors.Bitbucket;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>One connectivity check (REQ-008 AC1).</summary>
/// <param name="Detail">What was seen, or the error message; never a token.</param>
public sealed record ConnectivityCheck(string System, bool Ok, string Detail);

/// <summary>A stored token and when it expires (REQ-008 AC2).</summary>
/// <param name="DaysLeft"><c>null</c> when no expiry is recorded.</param>
public sealed record TokenExpiry(string Secret, string UsedFor, bool Stored, DateOnly? Expires, int? DaysLeft)
{
  /// <summary>Warn from 14 days before the expiry (and after it).</summary>
  public bool Warn => DaysLeft is <= HealthService.WarningDays;
}

/// <summary>Whether the factory can work tonight: connectivity and token expiry (REQ-008).</summary>
public sealed class HealthService(
  IIssueTracker jira,
  ISourceControl bitbucket,
  IBuildServer teamCity,
  ISourceMirror mirror,
  ISecretProvider secrets,
  IEnumerable<IExecutor> executors,
  IOptions<FactoryOptions> options,
  IConfiguration configuration,
  TimeProvider time)
{
  public const int WarningDays = 14;

  private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

  public bool Demo => options.Value.Mode == FactoryMode.Demo;

  public async Task<IReadOnlyList<ConnectivityCheck>> CheckAsync(CancellationToken ct = default)
  {
    var o = options.Value;
    var repo = new RepositoryRef(o.BitbucketProjectKey, o.BitbucketRepositorySlug);
    return
    [
      await Check("Jira", async t => $"{Count((await jira.ListIssuesAsync(o.JiraProjectKey, t)).Count, "issue")} in {o.JiraProjectKey}", ct),
      await Check("Bitbucket", async t => $"{Count((await bitbucket.ListBranchesAsync(repo, t)).Count, "branch")} in {repo}", ct),
      // Reading a build that does not exist proves the server and the token without queuing anything.
      await Check("TeamCity", async t => { await teamCity.GetBuildAsync(1, t); return "reachable"; }, ct),
      await Check("Source mirror", async t =>
      {
        var snapshot = await mirror.RefreshAsync(o.BaseBranch, t);
        return $"{o.BaseBranch} at {snapshot.Commit[..Math.Min(12, snapshot.Commit.Length)]}";
      }, ct),
      await CopilotAsync(ct),
    ];
  }

  public async Task<IReadOnlyList<TokenExpiry>> TokensAsync(CancellationToken ct = default)
  {
    var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
    var list = new List<TokenExpiry>();
    foreach (var (secret, usedFor) in Tokens())
    {
      var stored = await StoredAsync(secret, ct);
      var expires = stored ? await secrets.GetExpiryAsync(secret, ct) : null;
      list.Add(new TokenExpiry(secret, usedFor, stored, expires, expires is { } e ? e.DayNumber - today.DayNumber : null));
    }

    return list;
  }

  private IEnumerable<(string Secret, string UsedFor)> Tokens()
  {
    string Name<T>(string section, Func<T, string> pick)
      where T : new() => pick(configuration.GetSection(section).Get<T>() ?? new T());

    yield return (Name<JiraOptions>(JiraOptions.Section, x => x.TokenSecret), "Jira");
    yield return (Name<BitbucketOptions>(BitbucketOptions.Section, x => x.TokenSecret), "Bitbucket");
    yield return (Name<TeamCityOptions>(TeamCityOptions.Section, x => x.TokenSecret), "TeamCity");
    yield return (Name<CopilotSdkOptions>(CopilotSdkOptions.Section, x => x.TokenSecret), "Copilot");
  }

  // Copilot cannot be called without a session; the check is that the token is there (or a CLI login is used).
  private async Task<ConnectivityCheck> CopilotAsync(CancellationToken ct)
  {
    var uses = executors.Select(e => e.Name).Where(n => n is "copilot-sdk" or "teamcity").ToList();
    if (uses.Count == 0)
    {
      return new ConnectivityCheck("Copilot", true, "not used: no Copilot executor is configured");
    }

    if (Demo)
    {
      return new ConnectivityCheck("Copilot", true, $"demo mode: {string.Join(", ", uses)} runs against a simulated agent and needs no Copilot token");
    }

    var secret = configuration.GetSection(CopilotSdkOptions.Section).Get<CopilotSdkOptions>()?.TokenSecret ?? "copilot-token";
    return await StoredAsync(secret, ct)
      ? new ConnectivityCheck("Copilot", true, $"token {secret} stored for {string.Join(", ", uses)}; a live session is the manual check in docs/copilot-executor.md")
      : new ConnectivityCheck("Copilot", false, $"token {secret} is not stored (needed by {string.Join(", ", uses)})");
  }

  private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}{(noun.EndsWith("ch", StringComparison.Ordinal) ? "es" : "s")}";

  private async Task<bool> StoredAsync(string secret, CancellationToken ct)
  {
    try
    {
      return (await secrets.GetSecretAsync(secret, ct)).Length > 0;
    }
    catch (SecretNotFoundException)
    {
      return false;
    }
  }

  private static async Task<ConnectivityCheck> Check(string system, Func<CancellationToken, Task<string>> probe, CancellationToken ct)
  {
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(Timeout);
    try
    {
      return new ConnectivityCheck(system, true, await probe(timeout.Token));
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      return new ConnectivityCheck(system, false, $"no answer within {Timeout.TotalSeconds:0} seconds");
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      return new ConnectivityCheck(system, false, e.Message);
    }
  }
}
