using System.Net.Http.Json;
using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Guard;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Verification;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of MutationTesting.feature (REQ-bgg8). Starting and ticking come from <see cref="DemoNightSteps"/>.</summary>
[Binding]
public sealed class MutationTestingSteps(DemoContext demo)
{
  private static readonly RepositoryRef Repo = new("ACME", "thermostat");

  private RecordingMutationTester? _tester;

  private IServiceProvider Services => demo.RequireApp().Services;

  [Given(@"^the factory runs in demo mode with a mutation tester that kills (\d+) of (\d+) mutants$")]
  public void GivenAMutationTester(int killed, int counted)
  {
    _tester = new RecordingMutationTester(new MutationResult(true, killed, counted - killed, 0, 0,
      string.Join('\n', Enumerable.Repeat("src/Acme.Thermostat/Thermostat.cs:24 Arithmetic mutation survived", counted - killed))));
    demo.App = new DemoApp { MutationTester = _tester };
  }

  [Then(@"^the run's page shows mutation testing ""(.+)""$")]
  public async Task ThenThePageShowsMutationTesting(string text) => Assert.Equal(text, (await ShownRunAsync()).Mutation);

  [Then("the run is not flagged for its mutation score")]
  public async Task ThenTheRunIsNotFlagged()
  {
    var shown = await ShownRunAsync();
    Assert.Null(shown.Row.MutationFlag);
    Assert.Equal(RunStatus.Succeeded, shown.Row.Run.Status);
  }

  [Then(@"^the run is flagged ""(.+)""$")]
  public async Task ThenTheRunIsFlagged(string flag)
  {
    var shown = await ShownRunAsync();
    Assert.Equal(flag, shown.Row.MutationFlag);
    Assert.Equal(RunStatus.Succeeded, shown.Row.Run.Status);
  }

  [Then(@"^the run's page names the surviving mutant ""(.+)""$")]
  public async Task ThenThePageNamesTheSurvivor(string survivor) => Assert.Contains(survivor, (await ShownRunAsync()).Survivors);

  [Then(@"^the pull request description says ""(.+)""$")]
  public async Task ThenTheDescriptionSays(string text)
  {
    var bitbucket = (InMemoryBitbucket)Services.GetRequiredService<ISourceControl>();
    Assert.Contains(text, Assert.Single(await bitbucket.ListPullRequestsAsync(Repo)).Description);
  }

  [Then(@"^the mutation tester was asked about ([\w./-]+) with the threshold (\d+)$")]
  public void ThenTheTesterWasAsked(string file, int threshold)
  {
    var call = Assert.Single(_tester!.Calls);
    Assert.Equal([file], UnifiedDiff.SourceFiles(call.Patch));
    Assert.Equal(new MutationSettings(threshold), call.Settings);
  }

  private async Task<RunDetailDto> ShownRunAsync()
  {
    var contexts = Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    int id;
    await using (var db = await contexts.CreateDbContextAsync())
    {
      id = Assert.Single(await db.Runs.AsNoTracking().ToListAsync()).Id;
    }

    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<RunDetailDto>($"/api/runs/{id}", WebApiSteps.Json))!;
  }

  /// <summary>Answers every mutation test with one result and records what it was asked.</summary>
  private sealed class RecordingMutationTester(MutationResult result) : IMutationTester
  {
    public List<(string Patch, MutationSettings Settings)> Calls { get; } = [];

    public Task<MutationResult> RunAsync(string checkout, string patch, MutationSettings settings, CancellationToken ct = default)
    {
      lock (Calls)
      {
        Calls.Add((patch, settings));
      }

      return Task.FromResult(result);
    }
  }
}
