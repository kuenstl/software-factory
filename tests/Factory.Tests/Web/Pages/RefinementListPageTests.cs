using Bunit;
using Factory.Tests.Support;
using Factory.Web.Components.Pages;
using Factory.Web.Hosting;

namespace Factory.Tests.Web.Pages;

/// <summary>REQ-002: the refinement list shows each ticket's latest refinement state and the next action.</summary>
public sealed class RefinementListPageTests : IDisposable
{
  private readonly PageHarness _page = new();

  public void Dispose() => _page.Dispose();

  [Fact]
  public async Task Open_WhenTicketsAreInEveryState_ShouldNameTheStateAndTheNextAction()
  {
    var refinements = _page.Service<RefinementService>();
    await _page.ApproveAsync("ACME-101");
    var drafted = await refinements.StartAsync("ACME-102", PageHarness.User);
    while (drafted.Step != Factory.Core.Domain.RefinementStep.Done)
    {
      (drafted, _) = await refinements.ReplyAsync(drafted.Id, drafted.Suggestion);
    }

    await refinements.StartAsync("ACME-103", PageHarness.User);

    var list = _page.Bunit.Render<RefinementList>();
    list.WaitForAssertion(() => Assert.NotEmpty(list.FindAll("#refinements tbody tr")));

    string Row(string key) => list.FindAll("#refinements tbody tr").Single(r => r.TextContent.Contains(key)).TextContent;
    Assert.Contains("Approved", Row("ACME-101"));
    Assert.Contains("View", Row("ACME-101"));
    Assert.Contains("Draft ready", Row("ACME-102"));
    Assert.Contains("Review draft", Row("ACME-102"));
    Assert.Contains("In conversation", Row("ACME-103"));
    Assert.Contains("Continue", Row("ACME-103"));
    Assert.Contains("Not refined", Row("ACME-104"));
    Assert.Contains("Not refined", Row("ACME-105"));
    Assert.Contains("5 to refine", list.Markup); // ACME-102 to ACME-106; the demo has ACME-105 and ACME-106 since REQ-022 and REQ-025
  }

  [Fact]
  public void Error_WhenRenderedOutsideARequest_ShouldShowNoRequestId()
  {
    var error = _page.Bunit.Render<Error>();

    Assert.DoesNotContain("Request ID", error.Markup);
  }
}
