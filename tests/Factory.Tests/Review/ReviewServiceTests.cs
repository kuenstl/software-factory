using Factory.Core.Domain;
using Factory.Core.Review;
using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Review;

/// <summary>REQ-007: decisions on findings survive a new review; posted findings are final; a later review sees what was acted on.</summary>
public sealed class ReviewServiceTests : IDisposable
{
  private readonly DemoHarness _app = new();

  public void Dispose() => _app.Dispose();

  private ReviewService Reviews => _app.Service<ReviewService>();

  private async Task<BoardEntry> NightAsync()
  {
    await _app.ApproveAsync("ACME-101");
    await _app.PlanNowAsync("ACME-101", "v1");
    await _app.TickAsync();
    return Assert.Single(await Reviews.LoadBoardAsync());
  }

  [Fact]
  public async Task ReviewAsync_WhenAFindingWasDecided_ShouldKeepTheDecision()
  {
    var entry = await NightAsync();
    var decided = entry.Findings[0];
    await Reviews.DecideAsync(decided.Id, accept: false, DemoHarness.User);

    await Reviews.ReviewAsync(entry.PullRequest.Id, DemoHarness.User);

    var again = Assert.Single(await Reviews.LoadBoardAsync());
    Assert.Contains(again.Findings, f => f.Id == decided.Id && f.Status == FindingStatus.Dismissed);
  }

  [Fact]
  public async Task DecideAsync_WhenTheFindingIsPosted_ShouldRefuse()
  {
    var entry = await NightAsync();
    await Reviews.DecideAsync(entry.Findings[0].Id, accept: true, DemoHarness.User);
    await Reviews.PostAcceptedAsync(entry.PullRequest.Id, DemoHarness.User);

    var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Reviews.DecideAsync(entry.Findings[0].Id, accept: false, DemoHarness.User));

    Assert.Equal("The finding is already posted", refused.Message);
  }

  [Fact]
  public async Task ReviewAsync_WhenThePostedLinesAreUnchanged_ShouldMarkNothingActedOn()
  {
    // REQ-007 AC15.
    var entry = await NightAsync();
    await PostAllAsync(entry);

    await Reviews.ReviewAsync(entry.PullRequest.Id, DemoHarness.User);

    Assert.All((await Reviews.LoadBoardAsync()).Single().Findings, f => Assert.Null(f.ActedOnAt));
  }

  [Fact]
  public async Task ReviewAsync_WhenAReviewFixChangedThePostedLines_ShouldMarkThemActedOn()
  {
    // REQ-007 AC15, ADR-h9xg: the demo's review fix moves the night end and adds the 05:59 case.
    var entry = await NightAsync();
    await PostAllAsync(entry);
    var outcome = await _app.Service<RunPlanningService>().StartReviewFixAsync((await Reviews.LoadBoardAsync()).Single(), DemoHarness.User);
    Assert.Empty(outcome.Problems);

    await _app.TickAsync();

    var spec = (await Reviews.LoadBoardAsync()).Single().Findings.Single(f => f.Category == ReviewCategories.SpecDeviation);
    Assert.NotNull(spec.ActedOnAt);
  }

  [Fact]
  public async Task ReviewAsync_WhenTheCriticRoundsEscalatedAFinding_ShouldSayWhyOnIt()
  {
    // REQ-mj26 AC9: implement-ticket has two critic rounds in the demo; a spec deviation is for a person.
    var entry = await NightAsync();

    var spec = entry.Findings.Single(f => f.Category == ReviewCategories.SpecDeviation);

    Assert.Equal(CriticRules.AboutSpec, spec.Escalation);
  }

  private async Task PostAllAsync(BoardEntry entry)
  {
    foreach (var finding in entry.Findings)
    {
      await Reviews.DecideAsync(finding.Id, accept: true, DemoHarness.User);
    }

    await Reviews.PostAcceptedAsync(entry.PullRequest.Id, DemoHarness.User);
  }
}
