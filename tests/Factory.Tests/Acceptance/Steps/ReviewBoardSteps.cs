using System.Net.Http.Json;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Persistence;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of ReviewBoard.feature (REQ-007). The night steps come from <see cref="DemoNightSteps"/>.</summary>
[Binding]
public sealed class ReviewBoardSteps(DemoContext demo)
{
  private const string User = "demo.developer";
  private static readonly RepositoryRef Repo = new("ACME", "thermostat");
  private string _movedFindingPath = "";

  private IServiceProvider Services => demo.RequireApp().Services;

  private ReviewService Reviews => Services.GetRequiredService<ReviewService>();

  [Then(@"^the review of the (v\d) pull request lists (\d+) hunks with the tiers (.+)$")]
  public async Task ThenTheReviewListsHunks(string version, int count, string tiers)
  {
    var review = (await EntryAsync(version)).Review!;
    Assert.True(count == review.Hunks.Count, string.Join("; ", review.Hunks.Select(h => $"{h.FilePath} {h.Tier} {h.TierSource}")));
    Assert.Equal(tiers.Replace(" and ", ", ").Split(", "), review.Hunks.Select(h => h.Tier.ToString().ToLowerInvariant()));
  }

  [Then(@"^the hunk that changes (\w+) has the method (\w+) as its context$")]
  public async Task ThenTheHunkHasTheContext(string changed, string member)
  {
    var hunk = (await EntryAsync("v1")).Review!.Hunks.Single(h => h.Diff.Split('\n').Any(l => l.StartsWith('+') && l.Contains(changed)) && h.FilePath.StartsWith("src/"));
    Assert.Equal(member, hunk.ContextName);
    Assert.Contains($"public double {member}(TimeOnly time)", hunk.Context);
  }

  [Then(@"^the hunk that declares (\w+) in the (v\d) pull request is (\w+) from the zone ""(.+)""$")]
  public async Task ThenTheHunkIsFromTheZone(string name, string version, string tier, string zone)
  {
    var hunk = await HunkDeclaringAsync(name, version);
    Assert.Equal(tier, hunk.Tier.ToString().ToLowerInvariant());
    Assert.Equal($"zone: {zone}", hunk.TierSource);
  }

  [Then(@"^the hunk that declares (\w+) in the (v\d) pull request is (\w+), raised by the reviewer above the zone ""(.+)""$")]
  public async Task ThenTheHunkIsRaisedAboveTheZone(string name, string version, string tier, string zone)
  {
    var hunk = await HunkDeclaringAsync(name, version);
    Assert.Equal((tier, ReviewRules.RaisedPrefix + zone), (hunk.Tier.ToString().ToLowerInvariant(), hunk.TierSource));
  }

  [Then(@"^the hunk that changes (\w+) in the (v\d) pull request is (\w+) from the zone ""(.+)""$")]
  public async Task ThenTheHunkThatChangesIsFromTheZone(string member, string version, string tier, string zone)
  {
    var hunk = await HunkChangingAsync(member, version);
    Assert.Equal((tier, $"zone: {zone}"), (hunk.Tier.ToString().ToLowerInvariant(), hunk.TierSource));
  }

  [Then(@"^the reviewer classified that hunk (\w+)$")]
  public async Task ThenTheReviewerClassifiedThatHunk(string tier) =>
    Assert.Equal(tier, (await HunkChangingAsync("EffectiveTarget", "v1")).ReviewerTier?.ToString().ToLowerInvariant());

  [Then(@"^the reviewer classified it (\w+)$")]
  public async Task ThenTheReviewerClassifiedIt(string tier) =>
    Assert.Equal(tier, (await HunkDeclaringAsync("NightEnd", "v1")).ReviewerTier?.ToString().ToLowerInvariant());

  [Then(@"^the (v\d) pull request has (\d+) findings kept and (\d+) dropped$")]
  public async Task ThenFindingsAreKept(string version, int kept, int dropped)
  {
    var entry = await EntryAsync(version);
    Assert.Equal(kept, entry.Findings.Count);
    Assert.Equal(dropped, entry.Review!.DroppedFindings);
  }

  [Then(@"^the (v\d) pull request shows its spec deviation with (\w+) confidence and its missing test with (\w+) confidence$")]
  public async Task ThenFindingsShowTheirConfidence(string version, string deviation, string missingTest)
  {
    var entry = await EntryAsync(version);
    var findings = (await ShownBoardAsync()).Single(e => e.PullRequestId == entry.PullRequest.Id).Findings;
    Assert.Equal(Enum.Parse<FindingConfidence>(deviation, true), Assert.Single(findings, f => f.Category == ReviewCategories.SpecDeviation).Confidence);
    Assert.Equal(Enum.Parse<FindingConfidence>(missingTest, true), Assert.Single(findings, f => f.Category == ReviewCategories.MissingTests).Confidence);
  }

  [Then("every reviewer session got the hunk, its context, the spec section and the acceptance criteria")]
  public void ThenEverySessionGotItsData()
  {
    var requests = demo.RequireApp().ReviewerRequests.ToList();
    Assert.NotEmpty(requests);
    Assert.Equal(requests.Count(r => r.Pass == 1), requests.Count(r => r.Pass == 2));
    Assert.All(requests, r =>
    {
      Assert.StartsWith("@@ ", r.Hunk);
      Assert.NotEmpty(r.Context);
      Assert.Contains("Rule", r.SpecSection);
      Assert.NotEmpty(r.AcceptanceCriteria);
      Assert.Contains("You review one hunk", r.Instructions);
    });
  }

  [Then("no reviewer session got the run report")]
  public void ThenNoSessionGotTheRunReport() =>
    Assert.All(demo.RequireApp().ReviewerRequests, r =>
    {
      var everything = string.Join('\n', r.Instructions, r.Hunk, r.Context, r.SpecSection, string.Join('\n', r.AcceptanceCriteria));
      Assert.DoesNotContain("canned demo result", everything);
      Assert.DoesNotContain("### Steps", everything);
    });

  [Then(@"^Bitbucket has no comment on the (v\d) pull request$")]
  public async Task ThenNoComment(string version) => Assert.Empty(await CommentsAsync(version));

  [When(@"^I accept every finding of the (v\d) pull request$")]
  public async Task WhenIAcceptEvery(string version)
  {
    foreach (var finding in (await EntryAsync(version)).Findings)
    {
      await Reviews.DecideAsync(finding.Id, accept: true, User);
    }
  }

  [When(@"^I dismiss the first finding of the (v\d) pull request$")]
  public async Task WhenIDismissTheFirst(string version) => await Reviews.DecideAsync((await EntryAsync(version)).Findings[0].Id, accept: false, User);

  [When(@"^I accept the other findings of the (v\d) pull request$")]
  public async Task WhenIAcceptTheOthers(string version)
  {
    foreach (var finding in (await EntryAsync(version)).Findings.Where(f => f.Status == FindingStatus.Open))
    {
      await Reviews.DecideAsync(finding.Id, accept: true, User);
    }
  }

  [When("I post the accepted findings")]
  public async Task WhenIPost()
  {
    foreach (var entry in await Reviews.LoadBoardAsync())
    {
      await Reviews.PostAcceptedAsync(entry.PullRequest.Id, User);
    }
  }

  [Then(@"^Bitbucket has (\d+) line comments? on the (v\d) pull request$")]
  public async Task ThenBitbucketHasComments(int count, string version)
  {
    var comments = await CommentsAsync(version);
    Assert.Equal(count, comments.Count);
    Assert.All(comments, c => Assert.NotNull(c.Anchor));
  }

  [Then(@"^the comment on ([\w/.]+) line (\d+) starts with ""(.+)""$")]
  public async Task ThenTheCommentStartsWith(string path, int line, string start)
  {
    var comment = Assert.Single(await CommentsAsync("v1"), c => c.Anchor?.Path == path && c.Anchor.Line == line);
    Assert.StartsWith(start, comment.Text);
  }

  [Given(@"^the first finding of the (v\d) pull request points at line (\d+) of its file$")]
  public async Task GivenTheFirstFindingPointsAt(string version, int line)
  {
    var first = (await EntryAsync(version)).Findings[0];
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var finding = await db.ReviewFindings.SingleAsync(f => f.Id == first.Id);
    finding.Line = line;
    await db.SaveChangesAsync();
    _movedFindingPath = finding.FilePath;
  }

  [Then(@"^the (v\d) pull request has one general comment, which names the file and line (\d+)$")]
  public async Task ThenOneGeneralCommentNamesTheLine(string version, int line)
  {
    var general = Assert.Single(await CommentsAsync(version), c => c.Anchor is null);
    Assert.StartsWith($"`{_movedFindingPath}` line {line}", general.Text);
  }

  [Then(@"^the audit log records (\d+) Bitbucket comments by ""(.+)""$")]
  public async Task ThenTheAuditLogRecordsComments(int count, string actor)
  {
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(500);
    Assert.Equal(count, entries.Count(e => e.Action == OutboundWriter.PullRequestComment && e.Actor == actor));
  }

  [Then(@"^the findings of the (v\d) pull request are posted$")]
  public async Task ThenTheFindingsArePosted(string version) =>
    Assert.All((await EntryAsync(version)).Findings, f => Assert.Equal((FindingStatus.Posted, User), (f.Status, f.PostedBy!)));

  [Then("the review board lists the v1 and the v2 pull request")]
  public async Task ThenTheBoardListsBoth()
  {
    var board = await ShownBoardAsync();
    foreach (var version in new[] { "v1", "v2" })
    {
      var id = (await EntryAsync(version)).PullRequest.Id;
      Assert.Contains(board, e => e.PullRequestId == id);
    }
  }

  [Then("the review board shows the reason of each kept finding")]
  public async Task ThenTheBoardShowsTheReasons()
  {
    var entry = await EntryAsync("v1");
    var shown = (await ShownBoardAsync()).Single(e => e.PullRequestId == entry.PullRequest.Id);
    Assert.Equal(entry.Findings.Select(f => f.Reason).Order(), shown.Findings.Select(f => f.Reason).Order());
  }

  private async Task<BoardEntry> EntryAsync(string version)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var runs = await db.Runs.AsNoTracking().Include(r => r.Result).ToListAsync();
    var branch = runs.Single(r => r.PromptVersion == version && r.TicketKey == "ACME-101").Result!.Branch;
    return (await Reviews.LoadBoardAsync()).Single(e => e.PullRequest.FromBranch == branch);
  }

  private async Task<ReviewedHunk> HunkChangingAsync(string member, string version) =>
    (await EntryAsync(version)).Review!.Hunks.Single(h => h.FilePath.StartsWith("src/", StringComparison.Ordinal) && h.Diff.Split('\n').Any(l => l.StartsWith('+') && l.Contains($" {member}(", StringComparison.Ordinal)));

  private async Task<ReviewedHunk> HunkDeclaringAsync(string name, string version) =>
    (await EntryAsync(version)).Review!.Hunks.Single(h => h.Diff.Split('\n').Any(l => l.StartsWith('+') && l.Contains($" {name} = ")));

  private async Task<IReadOnlyList<PullRequestComment>> CommentsAsync(string version)
  {
    var bitbucket = (Factory.Connectors.Fakes.InMemoryBitbucket)Services.GetRequiredService<ISourceControl>();
    return bitbucket.CommentsOf((await EntryAsync(version)).PullRequest.Id);
  }

  /// <summary>The review board as the UI reads it from the API (REQ-019).</summary>
  private async Task<List<BoardEntryDto>> ShownBoardAsync()
  {
    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<List<BoardEntryDto>>("/api/review", WebApiSteps.Json))!;
  }
}
