using Factory.Core.Domain;
using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Review;

/// <summary>REQ-007: decisions on findings survive a new review; posted findings are final.</summary>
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
}
