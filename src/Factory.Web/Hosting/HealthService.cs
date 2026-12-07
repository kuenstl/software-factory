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
/// <param name="Problem">Why the secret could not be read (for example the file's permissions), or <c>null</c>.</param>
public sealed record TokenExpiry(string Secret, string UsedFor, bool Stored, DateOnly? Expires, int? DaysLeft, string? Problem = null)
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
    var repo = o.Repository;
    return
    [
      await Check(TicketsName, async t => $"{Count((await jira.ListIssuesAsync(o.JiraProjectKey, t)).Count, "issue")} in {o.JiraProjectKey}", ct),
      await Check(CodeName, async t => $"{Count((await bitbucket.ListBranchesAsync(repo, t)).Count, "branch")} in {repo}", ct),
      // Reading a build that does not exist proves the server and the token without queuing anything.
      UsesTeamCity
        ? await Check("TeamCity", async t => { await teamCity.GetBuildAsync(1, t); return "reachable"; }, ct)
        : new ConnectivityCheck("TeamCity", true, "not used: the TeamCity executor is off"),
      await MirrorAsync(ct),
      await CopilotAsync(ct),
    ];
  }

  // Demo mode's fakes keep the names Jira and Bitbucket.
  private string TicketsName => options.Value.Providers.Tickets == TicketProvider.GitHub && !Demo ? "GitHub issues" : "Jira";

  private string CodeName => options.Value.Providers.Code == CodeProvider.GitHub && !Demo ? "GitHub code" : "Bitbucket";

  private bool UsesTeamCity => executors.Any(e => e.Name == "teamcity");

  // GitHub Actions takes the Copilot token from a repository secret; the orchestrator does not hold it.
  private bool UsesCopilot => executors.Any(e => e.Name is "copilot-sdk" or "teamcity");

  public async Task<IReadOnlyList<TokenExpiry>> TokensAsync(CancellationToken ct = default)
  {
    var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
    var list = new List<TokenExpiry>();
    foreach (var (secret, usedFor) in Tokens())
    {
      var (stored, problem) = await StoredAsync(secret, ct);
      DateOnly? expires = null;
      if (stored)
      {
        try
        {
          expires = await secrets.GetExpiryAsync(secret, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
          problem = e.Message;
        }
      }

      list.Add(new TokenExpiry(secret, usedFor, stored, expires, expires is { } d ? d.DayNumber - today.DayNumber : null, problem));
    }

    return list;
  }

  // Read-only: the night and the startup sync update the mirror; the page only looks at it.
  private async Task<ConnectivityCheck> MirrorAsync(CancellationToken ct)
  {
    try
    {
      return await mirror.PeekAsync(ct) is { } snapshot
        ? new ConnectivityCheck("Source mirror", true, $"at {snapshot.Commit[..Math.Min(12, snapshot.Commit.Length)]} in {snapshot.Path}")
        : new ConnectivityCheck("Source mirror", Demo, Demo ? "created on the first run" : "not cloned yet; the startup sync clones it from Bitbucket");
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      return new ConnectivityCheck("Source mirror", false, e.Message);
    }
  }

  private IEnumerable<(string Secret, string UsedFor)> Tokens()
  {
    string Name<T>(string section, Func<T, string> pick)
      where T : new() => pick(configuration.GetSection(section).Get<T>() ?? new T());

    // The providers of REQ-018: one GitHub token serves tickets, code and Actions.
    var providers = options.Value.Providers;
    var github = Name<Factory.Connectors.GitHub.GitHubOptions>(Factory.Connectors.GitHub.GitHubOptions.Section, x => x.TokenSecret);
    var gitHubUses = new List<string>();
    if (providers.Tickets == TicketProvider.Jira)
    {
      yield return (Name<JiraOptions>(JiraOptions.Section, x => x.TokenSecret), "Jira");
    }
    else
    {
      gitHubUses.Add("issues");
    }

    if (providers.Code == CodeProvider.Bitbucket)
    {
      yield return (Name<BitbucketOptions>(BitbucketOptions.Section, x => x.TokenSecret), "Bitbucket");
    }
    else
    {
      gitHubUses.Add("code");
    }

    if (executors.Any(e => e.Name == "github-actions") && !Demo)
    {
      gitHubUses.Add("Actions");
    }

    if (gitHubUses.Count > 0)
    {
      yield return (github, "GitHub " + string.Join(", ", gitHubUses));
    }
    if (UsesTeamCity)
    {
      yield return (Name<TeamCityOptions>(TeamCityOptions.Section, x => x.TokenSecret), "TeamCity");
    }

    if (UsesCopilot)
    {
      yield return (Name<CopilotSdkOptions>(CopilotSdkOptions.Section, x => x.TokenSecret), "Copilot");
    }
  }

  // Copilot cannot be called without a session; the check is that the token is there (or a CLI login is used).
  private async Task<ConnectivityCheck> CopilotAsync(CancellationToken ct)
  {
    var uses = executors.Select(e => e.Name).Where(n => n is "copilot-sdk" or "teamcity").ToList();
    if (uses.Count == 0 && executors.Any(e => e.Name == "github-actions"))
    {
      return new ConnectivityCheck("Copilot", true, "github-actions takes the Copilot token from the repository secret COPILOT_GITHUB_TOKEN");
    }
    var secret = configuration.GetSection(CopilotSdkOptions.Section).Get<CopilotSdkOptions>()?.TokenSecret ?? "copilot-token";
    if (uses.Count == 0)
    {
      return new ConnectivityCheck("Copilot", true, "not used: no Copilot executor is configured");
    }

    if (Demo)
    {
      return new ConnectivityCheck("Copilot", true, $"demo mode: {string.Join(", ", uses)} runs against a simulated agent and needs no Copilot token");
    }

    var (stored, problem) = await StoredAsync(secret, ct);
    return problem is not null ? new ConnectivityCheck("Copilot", false, $"token {secret} cannot be read: {problem}")
      : stored
      ? new ConnectivityCheck("Copilot", true, $"token {secret} stored for {string.Join(", ", uses)}; a live session is the manual check in docs/copilot-executor.md")
      : new ConnectivityCheck("Copilot", false, $"token {secret} is not stored (needed by {string.Join(", ", uses)})");
  }

  private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}{(noun.EndsWith("ch", StringComparison.Ordinal) ? "es" : "s")}";

  // Any failure of the provider is a problem to show, not a reason for the page to fail.
  private async Task<(bool Stored, string? Problem)> StoredAsync(string secret, CancellationToken ct)
  {
    try
    {
      return ((await secrets.GetSecretAsync(secret, ct)).Length > 0, null);
    }
    catch (SecretNotFoundException)
    {
      return (false, null);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      return (false, e.Message);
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
