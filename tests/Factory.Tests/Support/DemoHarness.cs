using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Refinement;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Support;

/// <summary>
/// A started demo-mode app and the steps the acceptance scenarios take to fill it: refine and
/// approve tickets, plan runs and tick the night runner. The acting user is the demo user.
/// </summary>
public sealed class DemoHarness : IDisposable
{
  public DemoHarness(DemoApp? app = null)
  {
    App = app ?? new DemoApp();
    // Starting the host runs the startup work (migrations, ticket sync) as in a real request.
    _ = App.Services;
  }

  public DemoApp App { get; }

  public T Service<T>()
    where T : notnull => (T)App.Services.GetService(typeof(T))!;

  /// <summary>Refines every ticket by accepting each proposal, approves it, then writes and approves its plan, as the acceptance steps do.</summary>
  public async Task ApproveAsync(params string[] keys)
  {
    await ApproveSpecAsync(keys);
    foreach (var key in keys)
    {
      await PlanSteps.ApprovePlanAsync(App.Services, key, User);
    }
  }

  /// <summary>Refines every ticket by accepting each proposal and approves its spec; no plan yet.</summary>
  public async Task ApproveSpecAsync(params string[] keys)
  {
    var refinements = Service<RefinementService>();
    foreach (var key in keys)
    {
      var refinement = await refinements.StartAsync(key, User);
      while (refinement.Step != RefinementStep.Done)
      {
        (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
      }

      await refinements.CheckAndApproveAsync(refinement.Id, User);
    }
  }

  /// <summary>Plans the ticket to start now with the FakeExecutor; <see cref="TickAsync"/> runs it.</summary>
  public Task PlanNowAsync(string key, params string[] versions) => PlanNowAsync(key, versions, FakeExecutor.ExecutorName);

  /// <summary>Plans the ticket to start now on the named executor.</summary>
  public async Task PlanNowAsync(string key, string[] versions, string executor)
  {
    var planning = Service<RunPlanningService>();
    var request = new PlanRequest([key], "implement-ticket", versions, executor, await planning.TonightAsync(), User, App.Time.GetUtcNow());
    var outcome = await planning.PlanAsync(request);
    Assert.True(outcome.Accepted, string.Join("; ", outcome.Problems));
  }

  public Task TickAsync() => Service<NightRunner>().TickAsync();

  public const string User = "demo.developer";

  public void Dispose() => App.Dispose();
}
