using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-002: the refinement service refuses edits that would break the conversation or the approval.</summary>
public sealed class RefinementServiceTests : IDisposable
{
  private readonly DemoHarness _app = new();

  public void Dispose() => _app.Dispose();

  private RefinementService Service => _app.Service<RefinementService>();

  private async Task<Refinement> DraftAsync(string key)
  {
    var refinement = await Service.StartAsync(key, DemoHarness.User);
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return refinement;
  }

  [Fact]
  public async Task StartAsync_WhenARefinementIsRunning_ShouldReturnIt()
  {
    var first = await Service.StartAsync("ACME-101", DemoHarness.User);

    var second = await Service.StartAsync("ACME-101", DemoHarness.User);

    Assert.Equal(first.Id, second.Id);
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenStillGrilling_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UpdateDraftAsync(refinement.Id, "spec", [], []));

    Assert.Equal("Only a draft can be edited.", refused.Message);
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenASubTaskIsMissing_ShouldRefuse()
  {
    var draft = await DraftAsync("ACME-101");

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.ImpactFiles, draft.SubTasks.Take(1).ToList()));

    Assert.StartsWith("There is one sub-task per rule", refused.Message);
  }

  [Fact]
  public async Task RestartAsync_WhenADraftExists_ShouldStartAgainWithoutTheDraft()
  {
    var draft = await DraftAsync("ACME-101");

    var restarted = await Service.RestartAsync(draft.Id, DemoHarness.User);

    Assert.Equal((RefinementState.Grilling, RefinementStep.Idea), (restarted.State, restarted.Step));
  }
}
