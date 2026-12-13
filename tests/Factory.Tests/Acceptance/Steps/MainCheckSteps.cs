using System.Net;
using System.Net.Http.Json;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of MainCheck.feature (REQ-s7r2). The night steps come from <see cref="DemoNightSteps"/>.</summary>
[Binding]
public sealed class MainCheckSteps(DemoContext demo)
{
  private string _deleted = "";

  private IServiceProvider Services => demo.RequireApp().Services;

  [Given("^main gets a commit that adds a file nobody changed$")]
  public async Task GivenMainGetsAnUnrelatedCommit()
  {
    var mirror = await MirrorAsync();
    await File.WriteAllTextAsync(Path.Combine(mirror, "MAIN-ONLY.md"), "main moved on\n");
    await CommitAsync(mirror, "main moves on");
  }

  [Given(@"^main gets a commit that deletes the first source file of the (v\d) pull request$")]
  public async Task GivenMainDeletesTheFile(string version)
  {
    var (id, _) = await PullRequestAsync(version);
    var diff = await Services.GetRequiredService<ISourceControl>().GetPullRequestDiffAsync(new RepositoryRef("ACME", "thermostat"), id);
    _deleted = DiffHunks.Parse(diff).Select(h => h.FilePath).First(p => p.StartsWith("src/", StringComparison.Ordinal));
    var mirror = await MirrorAsync();
    await Git.RunAsync(mirror, "rm", "--quiet", "--", _deleted);
    await CommitAsync(mirror, "main deletes " + _deleted);
  }

  [Then(@"^the (v\d) pull request is up to date with main$")]
  public async Task ThenUpToDate(string version) =>
    Assert.Equal(MainState.UpToDate, (await CheckAsync(version)).State);

  [Then(@"^the (v\d) pull request is (\d+) commits? behind main and merges cleanly$")]
  public async Task ThenBehindClean(string version, int behind)
  {
    var check = await CheckAsync(version);
    Assert.Equal((MainState.BehindClean, behind), (check.State, check.CommitsBehind));
  }

  [Then(@"^the (v\d) pull request is (\d+) commits? behind main and conflicts in that file$")]
  public async Task ThenBehindConflicts(string version, int behind)
  {
    var check = await CheckAsync(version);
    Assert.Equal((MainState.BehindConflicts, behind), (check.State, check.CommitsBehind));
    Assert.Equal([_deleted], check.Conflicts);
  }

  [Then(@"^GET /api/review/pull-requests/<(v\d)>/main answers (\w+)$")]
  public async Task ThenTheApiAnswersTheState(string version, string state)
  {
    var (id, _) = await PullRequestAsync(version);
    using var client = demo.RequireApp().CreateClient();
    var check = await client.GetFromJsonAsync<MainCheckDto>($"/api/review/pull-requests/{id}/main", WebApiSteps.Json);
    Assert.Equal(Enum.Parse<MainState>(state), check!.State);
  }

  [Then(@"^GET /api/review/pull-requests/(\d+)/main answers 404$")]
  public async Task ThenTheApiAnswersNotFound(int id)
  {
    using var client = demo.RequireApp().CreateClient();
    Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/review/pull-requests/{id}/main")).StatusCode);
  }

  private async Task<MainCheck> CheckAsync(string version)
  {
    var (id, _) = await PullRequestAsync(version);
    return (await Services.GetRequiredService<ReviewService>().CheckMainAsync(id))!;
  }

  private async Task<(int Id, string Branch)> PullRequestAsync(string version)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync(r => r.PromptVersion == version && r.TicketKey == "ACME-101");
    return (run.Result!.PullRequestId!.Value, run.Result.Branch!);
  }

  private async Task<string> MirrorAsync() =>
    (await Services.GetRequiredService<ISourceMirror>().RefreshAsync("main")).Path;

  private static async Task CommitAsync(string repository, string message)
  {
    await Git.RunAsync(repository, "add", "-A");
    var (exit, output) = await Git.RunAsync(repository, "-c", "user.name=main", "-c", "user.email=main@localhost", "commit", "--quiet", "-m", message);
    Assert.True(exit == 0, output);
  }
}
