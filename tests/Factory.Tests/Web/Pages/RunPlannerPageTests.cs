using Bunit;
using Factory.Tests.Support;
using Factory.Web.Components.Pages;
using Microsoft.AspNetCore.Components;

namespace Factory.Tests.Web.Pages;

/// <summary>REQ-003: the run planner page plans runs from approved specs and lists the night's runs.</summary>
public sealed class RunPlannerPageTests : IDisposable
{
  private readonly PageHarness _page = new();

  public void Dispose() => _page.Dispose();

  private IRenderedComponent<RunPlanner> Open()
  {
    var planner = _page.Bunit.Render<RunPlanner>();
    planner.WaitForAssertion(() => Assert.NotEmpty(planner.FindAll("#plan")));
    return planner;
  }

  private static Task Check(IRenderedComponent<RunPlanner> planner, string label, bool value = true) =>
    planner.FindAll("label.choice").Single(l => l.TextContent.Contains(label)).QuerySelector("input")!
      .ChangeAsync(new ChangeEventArgs { Value = value });

  [Fact]
  public void Open_WhenNoSpecIsApproved_ShouldPointToRefinementAndDisablePlanning()
  {
    var planner = Open();

    Assert.Contains("No approved spec yet.", planner.Markup);
    Assert.True(planner.Find("#plan").HasAttribute("disabled"));
    Assert.Contains("Nothing planned for this night yet.", planner.Markup);
  }

  [Fact]
  public async Task Plan_WhenTwoVersionsAreChosenToStartNow_ShouldListAnABPairAndCountTheBudget()
  {
    await _page.ApproveAsync("ACME-101");
    var planner = Open();

    await Check(planner, "ACME-101");
    await Check(planner, "v1");
    await Check(planner, "Start now");
    Assert.Equal("Plan 2 runs", planner.Find("#plan").TextContent);
    await planner.Find("form").SubmitAsync(EventArgs.Empty);

    // The page re-renders after the planning call returns; wait for it rather than race it.
    planner.WaitForAssertion(() => Assert.Equal(2, planner.FindAll("#runs tbody tr").Count));
    var rows = planner.FindAll("#runs tbody tr");
    Assert.All(rows, r => Assert.Contains("(A/B)", r.TextContent));
    Assert.All(rows, r => Assert.Contains("now", r.QuerySelector("td.when")!.TextContent));
    Assert.StartsWith("2 of", planner.Find("#budget").TextContent);
    Assert.False(planner.FindAll("label.choice").Single(l => l.TextContent.Contains("ACME-101")).QuerySelector("input")!.HasAttribute("checked"));
  }

  [Fact]
  public async Task Plan_WhenPlannedForTonight_ShouldStartInTheWindow()
  {
    await _page.ApproveAsync("ACME-101");
    var planner = Open();

    await Check(planner, "ACME-101");
    await planner.Find("form").SubmitAsync(EventArgs.Empty);

    planner.WaitForAssertion(() => Assert.Single(planner.FindAll("#runs tbody tr")));
    Assert.Contains("in the window", planner.Find("#runs td.when").TextContent);
  }

  [Fact]
  public async Task Check_WhenTheOnlyVersionIsUnchecked_ShouldDisablePlanning()
  {
    await _page.ApproveAsync("ACME-101");
    var planner = Open();
    await Check(planner, "ACME-101");

    await Check(planner, "v2", value: false);

    Assert.True(planner.Find("#plan").HasAttribute("disabled"));
  }

  [Fact]
  public async Task RunType_WhenChanged_ShouldOfferItsDefaultPromptVersion()
  {
    var planner = Open();

    await planner.Find("#run-type").ChangeAsync(new ChangeEventArgs { Value = "add-tests" });

    Assert.Contains(planner.FindAll("label.choice input[type=checkbox]"), i => i.HasAttribute("checked"));
  }
}
