using Bunit;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Refinement;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Support;

/// <summary>
/// Renders one Blazor page with bUnit against the services of a demo-mode app (ADR-0025),
/// so its event handlers run against the same fakes as the acceptance scenarios.
/// The signed-in user is the demo user.
/// </summary>
public sealed class PageHarness : IDisposable
{
  public PageHarness(DemoApp? app = null)
  {
    App = app ?? new DemoApp();
    // Starting the host runs the startup work (migrations, ticket sync) as in a real request.
    _ = App.Services;
    // A scope, because Blazor resolves some framework services per circuit.
    _scope = App.Services.CreateScope();
    Bunit.Services.AddFallbackServiceProvider(_scope.ServiceProvider);
    // bUnit's container answers IEnumerable<T> itself (empty), so the executors are passed on explicitly.
    Bunit.Services.AddSingleton(_scope.ServiceProvider.GetServices<IExecutor>());
    Bunit.AddAuthorization().SetAuthorized(User);
  }

  private readonly IServiceScope _scope;

  public DemoApp App { get; }

  public BunitContext Bunit { get; } = new();

  public T Service<T>()
    where T : notnull => (T)App.Services.GetService(typeof(T))!;

  /// <summary>Refines every ticket by accepting each proposal, then approves it, as the acceptance steps do.</summary>
  public async Task ApproveAsync(params string[] keys)
  {
    var refinements = Service<RefinementService>();
    foreach (var key in keys)
    {
      var refinement = await refinements.StartAsync(key, User);
      while (refinement.Step != RefinementStep.Done)
      {
        (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
      }

      await refinements.ApproveAsync(refinement.Id, User);
    }
  }

  /// <summary>Plans the ticket to start now with the FakeExecutor; <see cref="TickAsync"/> runs it.</summary>
  public Task PlanNowAsync(string key, params string[] versions) => PlanNowAsync(key, versions, FakeExecutor.ExecutorName);

  /// <summary>Plans the ticket to start now on the named executor.</summary>
  public async Task PlanNowAsync(string key, string[] versions, string executor)
  {
    var planning = Service<RunPlanningService>();
    var request = new PlanRequest([key], "implement-ticket", versions, executor, StartNow: true, await planning.TonightAsync(), User, App.Time.GetUtcNow());
    var outcome = await planning.PlanAsync(request);
    Assert.True(outcome.Accepted, string.Join("; ", outcome.Problems));
  }

  public Task TickAsync() => Service<NightRunner>().TickAsync();

  public const string User = "demo.developer";

  public void Dispose()
  {
    Bunit.Dispose();
    _scope.Dispose();
    App.Dispose();
  }
}
