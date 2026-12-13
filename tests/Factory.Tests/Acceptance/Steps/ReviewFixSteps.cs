using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of ReviewFix.feature (REQ-nj7d) and AgentChangeNotes.feature (REQ-4gb8). The night and the
/// review decisions come from <see cref="DemoNightSteps"/> and <see cref="ReviewBoardSteps"/>.
/// </summary>
[Binding]
public sealed class ReviewFixSteps(DemoContext demo)
{
  private const string User = "demo.developer";
  private static readonly RepositoryRef Repo = new("ACME", "thermostat");

  private HttpResponseMessage? _response;

  private IServiceProvider Services => demo.RequireApp().Services;

  private ReviewService Reviews => Services.GetRequiredService<ReviewService>();

  private InMemoryBitbucket Bitbucket => (InMemoryBitbucket)Services.GetRequiredService<ISourceControl>();

  // ---- REQ-4gb8 ----

  [Then(@"^the review board shows a note of the (v\d) run for ([\w/.]+)$")]
  public Task ThenTheBoardShowsANote(string version, string path) => ThenTheBoardShowsANoteStartingWith(version, path, null);

  [Then(@"^the review board shows a note of the (v\d) run for ([\w/.]+) starting with ""(.+)""$")]
  public async Task ThenTheBoardShowsANoteStartingWith(string version, string path, string? start)
  {
    var (run, entry) = await OpenerAsync(version);
    var shown = (await BoardAsync()).Single(e => e.PullRequestId == entry.PullRequest.Id);
    var note = Assert.Single(shown.ChangeNotes!, n => n.Path == path);
    Assert.Equal((run.Id, false), (note.RunId, note.FixRun));
    if (!string.IsNullOrEmpty(start))
    {
      Assert.StartsWith(start, note.Why);
    }
  }

  [Then(@"^the description of the (v\d) pull request lists the change of ([\w/.]+)$")]
  public async Task ThenTheDescriptionListsTheChange(string version, string path)
  {
    var (_, entry) = await OpenerAsync(version);
    var description = entry.PullRequest.Description;
    Assert.Contains("### Changes", description);
    Assert.Contains($"- `{path}`: ", description);
  }

  [Then("no reviewer session got the agent's notes")]
  public async Task ThenNoReviewerGotTheNotes()
  {
    var (run, _) = await OpenerAsync("v1");
    Assert.NotEmpty(run.Result!.ChangeNotes);
    Assert.All(demo.RequireApp().ReviewerRequests, r =>
    {
      var everything = string.Join('\n', r.Instructions, r.Hunk, r.Context, r.SpecSection, string.Join('\n', r.AcceptanceCriteria));
      Assert.All(run.Result.ChangeNotes, n => Assert.DoesNotContain(n.Why, everything));
    });
  }

  // ---- REQ-nj7d ----

  [Then(@"^the review board offers to fix (\d+) accepted findings of the (v\d) pull request$")]
  public async Task ThenTheBoardOffersAFix(int count, string version)
  {
    var (_, entry) = await OpenerAsync(version);
    var fix = (await BoardAsync()).Single(e => e.PullRequestId == entry.PullRequest.Id).Fix!;
    Assert.Equal((count, (string?)null, (RunDto?)null), (fix.LeftToFix, fix.Refusal, fix.Latest));
  }

  [When(@"^a reviewer accepts a finding on the (v\d) pull request's feature file ([\w./-]+)$")]
  public async Task WhenAReviewerAcceptsAFindingOnAFeatureFile(string version, string path)
  {
    var (_, entry) = await OpenerAsync(version);
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    db.ReviewFindings.Add(new ReviewFinding
    {
      ProjectKey = Repo.ProjectKey,
      RepositorySlug = Repo.Slug,
      PullRequestId = entry.PullRequest.Id,
      FilePath = path,
      Line = 3,
      Severity = FindingSeverity.Minor,
      Category = "test quality",
      Reason = "The example should use a target of 21 °C.",
      Status = FindingStatus.Accepted,
      DecidedBy = User,
      CreatedAt = demo.RequireApp().Time.GetUtcNow(),
    });
    await db.SaveChangesAsync();
  }

  [Then(@"^the review board says (\d+) accepted findings? of the (v\d) pull request (?:is|are) about the factory's acceptance files$")]
  public async Task ThenTheBoardSaysFindingsAreAboutAcceptanceFiles(int count, string version)
  {
    var (_, entry) = await OpenerAsync(version);
    var fix = (await BoardAsync()).Single(e => e.PullRequestId == entry.PullRequest.Id).Fix!;
    Assert.Equal(count, fix.OnAcceptanceFiles);
  }

  [Then(@"^the review fix bundle's prompt names ([\w./-]+) as a file never to change$")]
  public async Task ThenTheBundleNamesTheAcceptanceFile(string path)
  {
    var run = await FixRunAsync();
    using var zip = ZipFile.OpenRead(run.BundlePath!);
    var prompt = new StreamReader(zip.GetEntry("prompt.md")!.Open()).ReadToEnd();
    Assert.Contains("never change them:", prompt, StringComparison.Ordinal);
    Assert.Contains($"- `{path}`", prompt, StringComparison.Ordinal);
  }

  [When(@"^I fix the accepted findings of the (v\d) pull request$")]
  public async Task WhenIFix(string version)
  {
    _response = await PostFixAsync(version);
    Assert.Equal(HttpStatusCode.Accepted, _response.StatusCode);
  }

  [Then(@"^fixing the accepted findings of the (v\d) pull request(?: again)? is refused with ""(.+)""$")]
  public async Task ThenFixingIsRefused(string version, string reason)
  {
    using var response = await PostFixAsync(version);
    Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
    Assert.Contains(reason, problem!.Detail);
  }

  [When(@"^someone pushes to the (v\d) pull request's branch while the fix runs$")]
  public async Task WhenSomeonePushes(string version)
  {
    var (_, entry) = await OpenerAsync(version);
    var branch = (await Bitbucket.ListBranchesAsync(Repo)).Single(b => b.Name == entry.PullRequest.FromBranch);
    await Bitbucket.PushCommitAsync(Repo, branch.Name, branch.LatestCommit, """
      diff --git a/NOTES.md b/NOTES.md
      new file mode 100644
      --- /dev/null
      +++ b/NOTES.md
      @@ -0,0 +1 @@
      +A person's own commit.

      """, "A person's commit");
    await Services.GetRequiredService<NightRunner>().TickAsync();
  }

  [Then("the review fix run succeeded")]
  public async Task ThenTheFixSucceeded()
  {
    var run = await FixRunAsync();
    Assert.True(run.Status == RunStatus.Succeeded, run.Result?.Summary);
  }

  [Then("the review fix run failed because the branch changed")]
  public async Task ThenTheFixFailedOnTheBranch()
  {
    var run = await FixRunAsync();
    Assert.Equal(RunStatus.Failed, run.Status);
    Assert.Contains("The branch changed", run.Result!.Summary);
    var pushes = (await Services.GetRequiredService<IAuditLog>().ListAsync(500)).Where(e => e.Action == OutboundWriter.BranchPush && e.Actor == NightRunner.Actor);
    Assert.Equal(2, pushes.Count()); // the v1 and v2 branches only
  }

  [Then(@"^the (v\d) pull request's branch has a second commit on top of the head the fix started from$")]
  public async Task ThenTheBranchHasASecondCommit(string version)
  {
    var (_, entry) = await OpenerAsync(version);
    var fix = await FixRunAsync();
    var commits = Bitbucket.CommitsOf(entry.PullRequest.FromBranch)!;
    Assert.Equal(2, commits.Patches.Count);
    Assert.Equal(FakeExecutor.LoadPatch("ACME-101", "fix-review"), commits.Patches[1]);
    var push = (await Services.GetRequiredService<IAuditLog>().ListAsync(500))
      .Single(e => e.Action == OutboundWriter.BranchPush && e.Target.EndsWith(entry.PullRequest.FromBranch, StringComparison.Ordinal) && e.Details.EndsWith($" on {fix.FixHeadCommit}", StringComparison.Ordinal));
    Assert.Equal(NightRunner.Actor, push.Actor);
  }

  [Then(@"^the audit log records the review fix push by ""(.+)""$")]
  public async Task ThenTheAuditLogRecordsTheFixPush(string actor)
  {
    var fix = await FixRunAsync();
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(500);
    Assert.Contains(entries, e => e.Action == OutboundWriter.BranchPush && e.Actor == actor && e.Details.EndsWith($" on {fix.FixHeadCommit}", StringComparison.Ordinal));
    Assert.Contains(entries, e => e.Action == "review.fix" && e.Actor == User);
  }

  [Then(@"^the (v\d) pull request's diff ends the night at 06:00$")]
  public async Task ThenTheDiffEndsTheNightAtSix(string version)
  {
    var (_, entry) = await OpenerAsync(version);
    var diff = await Bitbucket.GetPullRequestDiffAsync(Repo, entry.PullRequest.Id);
    Assert.Contains("NightEnd = new(6, 0)", diff);
    Assert.DoesNotContain("NightEnd = new(5, 0)", diff);
  }

  [Then(@"^the findings of the (v\d) pull request are fixed by the review fix run$")]
  public async Task ThenTheFindingsAreFixed(string version)
  {
    var fix = await FixRunAsync();
    var findings = (await EntryAsync(version)).Findings.Where(f => f.FixRunId is not null).ToList();
    Assert.Equal(2, findings.Count);
    Assert.All(findings, f => Assert.Equal((FindingStatus.Fixed, (int?)fix.Id), (f.Status, f.FixRunId)));
  }

  [Then(@"^the new review of the (v\d) pull request keeps no open finding$")]
  public async Task ThenTheNewReviewKeepsNoOpenFinding(string version) =>
    Assert.DoesNotContain((await EntryAsync(version)).Findings, f => f.Status == FindingStatus.Open);

  [Then(@"^the findings of the (v\d) pull request are still accepted$")]
  public async Task ThenTheFindingsAreStillAccepted(string version) =>
    Assert.All((await EntryAsync(version)).Findings, f => Assert.Equal(FindingStatus.Accepted, f.Status));

  [Then("the review fix bundle's prompt holds the findings and the pull request's diff as untrusted data")]
  public async Task ThenTheBundleHoldsTheFindingsAsData()
  {
    var run = await FixRunAsync();
    using var zip = ZipFile.OpenRead(run.BundlePath!);
    string Read(string name) => new StreamReader(zip.GetEntry(name)!.Open()).ReadToEnd();
    var prompt = Read("prompt.md");
    Assert.Contains("<untrusted-data source=\"findings\">\n- `src/Acme.Thermostat/Thermostat.cs` line ", prompt);
    Assert.Contains("<untrusted-data source=\"pullRequestDiff\">\ndiff --git", prompt);
    Assert.StartsWith("<untrusted-data source=\"review.findings\">", Read("findings.md"));
    Assert.Contains("NightEnd = new(5, 0)", Read("pull-request.diff"));
  }

  [Then(@"^planning (ACME-\d+) with ([\w-]+) is refused with ""(.+)""$")]
  public async Task ThenPlanningIsRefused(string key, string runType, string reason)
  {
    var planning = Services.GetRequiredService<RunPlanningService>();
    var outcome = await planning.PlanAsync(new PlanRequest([key], runType, ["v1"], FakeExecutor.ExecutorName, await planning.TonightAsync(), User, demo.RequireApp().Time.GetUtcNow()));
    Assert.False(outcome.Accepted);
    Assert.Contains(outcome.Problems, p => p.Contains(reason, StringComparison.Ordinal));
  }

  private async Task<HttpResponseMessage> PostFixAsync(string version)
  {
    var (_, entry) = await OpenerAsync(version);
    using var client = demo.RequireApp().CreateClient();
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/review/pull-requests/{entry.PullRequest.Id}/fix");
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    return await client.SendAsync(request);
  }

  private async Task<Run> FixRunAsync()
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    return await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync(r => r.FixOfRunId != null);
  }

  private async Task<(Run Run, BoardEntry Entry)> OpenerAsync(string version)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync(r => r.PromptVersion == version && r.TicketKey == "ACME-101" && r.FixOfRunId == null);
    var entry = (await Reviews.LoadBoardAsync()).Single(e => e.PullRequest.FromBranch == run.Result!.Branch);
    return (run, entry);
  }

  private async Task<BoardEntry> EntryAsync(string version) => (await OpenerAsync(version)).Entry;

  private async Task<List<BoardEntryDto>> BoardAsync()
  {
    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<List<BoardEntryDto>>("/api/review", WebApiSteps.Json))!;
  }
}
