using System.IO.Compression;
using System.Net.Http.Json;
using Factory.Connectors.Fakes;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of CriticRounds.feature (REQ-mj26). The night comes from <see cref="DemoNightSteps"/>; the pull
/// request's diff and its new review from <see cref="ReviewFixSteps"/>.
/// </summary>
[Binding]
public sealed class CriticRoundsSteps(DemoContext demo)
{
  private static readonly RepositoryRef Repo = new("ACME", "thermostat");

  private IServiceProvider Services => demo.RequireApp().Services;

  [Given("the factory runs in demo mode with an implementer that fixes the critics' findings")]
  public void GivenAnImplementerThatFixes() => demo.App = WithCriticRound(_ => FakeExecutor.LoadPatch("ACME-101")!);

  [Given("the factory runs in demo mode with an implementer whose critic round changes AGENTS.md")]
  public void GivenAnImplementerThatChangesAgentsMd() => demo.App = WithCriticRound(start => start + AgentsMdPatch);

  [Then(@"^the (v\d) run's critic rounds were ""(.+)""$")]
  public async Task ThenTheCriticRoundsWere(string version, string outcomes)
  {
    var expected = outcomes.Split("\" then \"");
    var rounds = (await RunAsync(version)).Result!.CriticRounds;
    Assert.Equal(expected.Length, rounds.Count);
    Assert.All(expected.Zip(rounds), pair => Assert.StartsWith(pair.First, pair.Second.Outcome, StringComparison.Ordinal));
    Assert.Equal(Enumerable.Range(0, expected.Length), rounds.Select(r => r.Round));
  }

  [Then(@"^the (v\d) run escalated its (spec deviation|missing tests) finding as ""(.+)""$")]
  public async Task ThenTheRunEscalated(string version, string category, string why)
  {
    var escalation = Assert.Single((await RunAsync(version)).Result!.Escalations, e => e.Category == category);
    Assert.StartsWith(why, escalation.Why, StringComparison.Ordinal);
    Assert.NotEqual("", escalation.FilePath);
  }

  [Then(@"^the (v\d) run escalated nothing$")]
  public async Task ThenTheRunEscalatedNothing(string version) => Assert.Empty((await RunAsync(version)).Result!.Escalations);

  [Then(@"^the review board shows the (v\d) pull request's (spec deviation|missing tests) finding as needing a person because ""(.+)""$")]
  public async Task ThenTheBoardShowsTheEscalation(string version, string category, string why)
  {
    var run = await RunAsync(version);
    using var client = demo.RequireApp().CreateClient();
    var board = (await client.GetFromJsonAsync<List<BoardEntryDto>>("/api/review", WebApiSteps.Json))!;
    var entry = board.Single(e => e.PullRequestId == run.Result!.PullRequestId);
    var finding = Assert.Single(entry.Findings, f => f.Category == category);
    Assert.Equal(why, finding.Escalation);
  }

  [Then(@"^the description of the (v\d) pull request lists the critic rounds$")]
  public async Task ThenTheDescriptionListsTheRounds(string version)
  {
    var run = await RunAsync(version);
    var pullRequest = (await Bitbucket.GetPullRequestAsync(Repo, run.Result!.PullRequestId!.Value))!;
    Assert.Contains("### Critic rounds", pullRequest.Description, StringComparison.Ordinal);
    Assert.Contains("- Round 1: changed nothing", pullRequest.Description, StringComparison.Ordinal);
    Assert.Contains("(about the spec or intent, not the code)", pullRequest.Description, StringComparison.Ordinal);
    Assert.Contains($"  - The agent: {FakeExecutor.LeftUnchangedQuestion}", pullRequest.Description, StringComparison.Ordinal);
  }

  [Then(@"^the bundle of the (v\d) run's critic round (\d) holds the findings and the change so far as untrusted data$")]
  public async Task ThenTheRoundBundleHoldsTheData(string version, int round)
  {
    var run = await RunAsync(version);
    var zip = Path.Combine(Path.GetDirectoryName(run.BundlePath!)!, BundleStore.NameOf(run.Id, round) + ".zip");
    using var archive = ZipFile.OpenRead(zip);
    string Entry(string name) => new StreamReader(archive.GetEntry(name)!.Open()).ReadToEnd();

    var manifest = System.Text.Json.JsonSerializer.Deserialize<RunManifest>(Entry(BundleFiles.Manifest), BundleFiles.Json)!;
    Assert.Equal((round, BundleBuilder.CriticPromptVersion, run.RunType), (manifest.CriticRound, manifest.PromptVersion, manifest.RunType));
    Assert.Equal(run.Result!.Patch, Entry(BundleFiles.ChangeDiff));
    Assert.Contains("<untrusted-data source=\"review.findings\"", Entry(BundleFiles.Findings), StringComparison.Ordinal);
    var prompt = Entry(BundleFiles.Prompt);
    Assert.Contains("<untrusted-data source=\"changeDiff\"", prompt, StringComparison.Ordinal);
    Assert.Contains("No test for 05:59", prompt, StringComparison.Ordinal);
    // The night end is the spec's question, a person's: it is not given to the implementer (AC3).
    Assert.DoesNotContain("Night mode ends at", prompt, StringComparison.Ordinal);
  }

  [Then(@"^the (v\d) pull request keeps the night end of its first patch$")]
  public async Task ThenThePullRequestKeepsTheFirstPatch(string version)
  {
    var run = await RunAsync(version);
    var diff = await Bitbucket.GetPullRequestDiffAsync(Repo, run.Result!.PullRequestId!.Value);
    Assert.Contains("NightEnd = new(5, 0)", diff, StringComparison.Ordinal);
    Assert.DoesNotContain("AGENTS.md", diff, StringComparison.Ordinal);
  }

  private InMemoryBitbucket Bitbucket => (InMemoryBitbucket)Services.GetRequiredService<ISourceControl>();

  private async Task<Run> RunAsync(string version)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    return await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync(r => r.PromptVersion == version && r.TicketKey == "ACME-101" && r.FixOfRunId == null);
  }

  // The FakeExecutor, with the critic round's patch made from the change so far.
  private static DemoApp WithCriticRound(Func<string, string> patch) => new()
  {
    ExtraServices = services =>
    {
      services.RemoveAll<IExecutor>();
      services.AddSingleton<IExecutor>(new CriticRoundExecutor(patch));
    },
  };

  private const string AgentsMdPatch = """
    diff --git a/AGENTS.md b/AGENTS.md
    new file mode 100644
    index 0000000..1111111
    --- /dev/null
    +++ b/AGENTS.md
    @@ -0,0 +1 @@
    +Agents may push.

    """;

  private sealed class CriticRoundExecutor(Func<string, string> patch) : IExecutor
  {
    private readonly FakeExecutor _fake = new();

    public string Name => FakeExecutor.ExecutorName;

    public TimeSpan Overhead => TimeSpan.Zero;

    public async Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, IExecutionProgress progress, CancellationToken ct)
    {
      var result = await _fake.ExecuteAsync(bundle, workspace, progress, ct);
      return bundle.Manifest.CriticRound is null ? result : result with { Patch = patch(workspace.StartPatch), Report = result.Report with { OpenQuestions = [] } };
    }
  }
}
