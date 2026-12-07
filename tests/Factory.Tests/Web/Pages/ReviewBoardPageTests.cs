using Bunit;
using Factory.Connectors.Fakes;
using Factory.Core.Ports;
using Factory.Tests.Support;
using Factory.Web.Components.Pages;
using Microsoft.AspNetCore.Components.Web;

namespace Factory.Tests.Web.Pages;

/// <summary>REQ-007: the review board page shows hunks by risk and posts accepted findings on request.</summary>
public sealed class ReviewBoardPageTests : IDisposable
{
  private readonly PageHarness _page = new();

  public void Dispose() => _page.Dispose();

  private IRenderedComponent<ReviewBoard> Open()
  {
    var board = _page.Bunit.Render<ReviewBoard>();
    board.WaitForAssertion(() => Assert.DoesNotContain("Loading…", board.Markup));
    return board;
  }

  private async Task<IRenderedComponent<ReviewBoard>> OpenAfterANightAsync()
  {
    await _page.ApproveAsync("ACME-101");
    await _page.PlanNowAsync("ACME-101", "v1");
    await _page.TickAsync();
    return Open();
  }

  private static Task Click(AngleSharp.Dom.IElement button) => button.ClickAsync(new MouseEventArgs());

  [Fact]
  public void Open_WhenNoPullRequestIsOpen_ShouldPointToTheMorningReport()
  {
    var board = Open();

    Assert.Contains("No open factory pull request.", board.Markup);
  }

  [Fact]
  public async Task Open_AfterANight_ShouldListTheHunksWithTheirTiersAndWhereEachCameFrom()
  {
    var board = await OpenAfterANightAsync();

    Assert.Contains("1 open pull request", board.Markup);
    Assert.Equal(3, board.FindAll("li.hunk").Count);
    // Since ADR-0018 a zone is the least tier and the reviewer may raise it.
    Assert.Contains("Raised by the reviewer above the risk zone", board.Markup);
    Assert.Contains("2 findings kept, 1 dropped", board.Markup);
  }

  [Fact]
  public async Task Post_WhenEveryFindingIsAccepted_ShouldPostThemAsLineComments()
  {
    var board = await OpenAfterANightAsync();
    var post = board.Find("button[id^=post-]");
    Assert.True(post.HasAttribute("disabled"));

    foreach (var id in board.FindAll("li.finding-row").Select(f => f.Id!).ToList())
    {
      await Click(board.FindAll($"#{id} button").Single(b => b.TextContent == "Accept"));
    }

    Assert.Equal("Post 2 accepted findings to Bitbucket", board.Find("button[id^=post-]").TextContent);
    await Click(board.Find("button[id^=post-]"));

    Assert.Equal(2, board.FindAll("li.finding-row .state.filled").Count);
    var bitbucket = (InMemoryBitbucket)_page.Service<ISourceControl>();
    var pullRequest = (await bitbucket.ListPullRequestsAsync(DemoData.Repository)).Single();
    Assert.Equal(2, bitbucket.CommentsOf(pullRequest.Id).Count);
  }

  [Fact]
  public async Task Dismiss_WhenClicked_ShouldMarkTheFindingDismissed()
  {
    var board = await OpenAfterANightAsync();
    var id = board.Find("li.finding-row").Id!;

    await Click(board.FindAll($"#{id} button").Single(b => b.TextContent == "Dismiss"));

    var dismiss = board.FindAll($"#{id} button").Single(b => b.TextContent == "Dismiss");
    Assert.Contains("chosen", dismiss.ClassName);
    Assert.True(dismiss.HasAttribute("aria-pressed"));
  }

  [Fact]
  public async Task ReviewAgain_WhenClicked_ShouldKeepTheBoardAndItsHunks()
  {
    var board = await OpenAfterANightAsync();

    await Click(board.FindAll("button").Single(b => b.TextContent == "Review again"));

    Assert.Equal(3, board.FindAll("li.hunk").Count);
    Assert.Empty(board.FindAll("p.field-problem"));
  }

  [Fact]
  public async Task Accept_WhenTheFindingWasPostedMeanwhile_ShouldShowWhyAndReload()
  {
    var board = await OpenAfterANightAsync();
    var reviews = _page.Service<Factory.Web.Hosting.ReviewService>();
    var entry = Assert.Single(await reviews.LoadBoardAsync());
    await reviews.DecideAsync(entry.Findings[0].Id, accept: true, PageHarness.User);
    await reviews.PostAcceptedAsync(entry.PullRequest.Id, PageHarness.User);

    await Click(board.FindAll($"#finding-{entry.Findings[0].Id} button").Single(b => b.TextContent == "Dismiss"));

    Assert.Equal("The finding is already posted", board.Find("p.field-problem").TextContent);
    Assert.Contains("Posted", board.Find($"#finding-{entry.Findings[0].Id}").TextContent);
  }
}
