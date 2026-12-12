using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Review;

/// <summary>REQ-007 AC13: findings of the listed tiers are posted by the factory right after the review.</summary>
public sealed class AutoPostTests : IDisposable
{
  private readonly FactoryConfigCopy _config = new();

  public void Dispose() => _config.Dispose();

  [Fact]
  public async Task LoadAsync_WhenAutoPostNamesAnUnknownTier_ShouldReportAProblem()
  {
    _config.Replace("risk-zones.yaml", "autoPost: []", "autoPost: [urgent]");

    var result = await _config.LoadAsync();

    Assert.Contains(result.Problems, p => p.Message.Contains("autoPost: \"urgent\""));
  }

  [Fact]
  public async Task ReviewAsync_WhenAutoPostListsHigh_ShouldPostOnlyTheHighFindingsAsTheFactory()
  {
    _config.Replace("risk-zones.yaml", "autoPost: []", "autoPost: [high]");
    using var app = new DemoApp { ConfigDirectory = _config.Directory };
    var services = app.Services;
    var refinements = services.GetRequiredService<RefinementService>();
    var refinement = await refinements.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    await refinements.CheckAndApproveAsync(refinement.Id, "dev");
    await PlanSteps.ApprovePlanAsync(services, "ACME-101");
    var planning = services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v1"], FakeExecutor.ExecutorName, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));

    await services.GetRequiredService<NightRunner>().TickAsync();

    var entry = Assert.Single(await services.GetRequiredService<ReviewService>().LoadBoardAsync());
    var comment = Assert.Single(((InMemoryBitbucket)services.GetRequiredService<ISourceControl>()).CommentsOf(entry.PullRequest.Id));
    Assert.Equal(new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 13), comment.Anchor);
    // The night-end finding: its hunk is medium by zone and raised to high by the reviewer (ADR-0018).
    Assert.Equal((FindingStatus.Posted, NightRunner.Actor), (entry.Findings.Single(f => f.Tier == RiskTier.High).Status, entry.Findings.Single(f => f.Tier == RiskTier.High).PostedBy!));
    Assert.Equal(FindingStatus.Open, entry.Findings.Single(f => f.Tier == RiskTier.Medium).Status);
  }
}
