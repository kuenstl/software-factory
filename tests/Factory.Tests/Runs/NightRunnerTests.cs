using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Review;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Runs;

/// <summary>REQ-004 and REQ-005: runs end in a final state whatever happens after they start.</summary>
public sealed class NightRunnerTests
{
  /// <summary>A reviewer whose session times out on its own (not because the factory stops).</summary>
  private sealed class TimingOutReviewer : IHunkReviewer
  {
    public Task<HunkReview> ReviewAsync(HunkReviewRequest request, CancellationToken ct = default) => throw new TaskCanceledException("The reviewer session timed out");
  }

  [Fact]
  public async Task RecoverAsync_WhenARunWasLeftRunning_ShouldEndItAsCancelledInfrastructure()
  {
    using var app = new DemoApp();
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using (var db = await contexts.CreateDbContextAsync())
    {
      db.Runs.Add(new Run { TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v2", Executor = "fake", Status = RunStatus.Running, Night = new DateOnly(2026, 11, 19) });
      await db.SaveChangesAsync();
    }

    var ended = await app.Services.GetRequiredService<NightRunner>().RecoverAsync();

    await using var check = await contexts.CreateDbContextAsync();
    var run = await check.Runs.Include(r => r.Result).SingleAsync(r => r.Id == Assert.Single(ended));
    Assert.Equal((RunStatus.Cancelled, FailureCategory.Infrastructure, NightRunner.Interrupted), (run.Status, run.Result!.FailureCategory!.Value, run.Result.Summary));
  }

  [Fact]
  public async Task TickAsync_WhenTheReviewTimesOut_ShouldKeepTheRunSucceededAndAuditTheFailure()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IHunkReviewer, TimingOutReviewer>() };
    var refinements = app.Services.GetRequiredService<RefinementService>();
    var refinement = await refinements.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    await refinements.ApproveAsync(refinement.Id, "dev");
    var planning = app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, true, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));

    await app.Services.GetRequiredService<NightRunner>().TickAsync();

    await using var db = await app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal(RunStatus.Succeeded, run.Status);
    Assert.NotNull(run.Result!.PullRequestId);
    Assert.Contains(await app.Services.GetRequiredService<IAuditLog>().ListAsync(100), e => e.Action == "review.failed");
  }

  [Fact]
  public async Task TickAsync_WhenARunFinished_ShouldKeepItsTrajectoryReadableOnlyByTheServiceAccount()
  {
    using var app = new DemoApp();
    var refinements = app.Services.GetRequiredService<RefinementService>();
    var refinement = await refinements.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    await refinements.ApproveAsync(refinement.Id, "dev");
    var planning = app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, true, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));

    await app.Services.GetRequiredService<NightRunner>().TickAsync();

    await using var db = await app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var path = (await db.Runs.Include(r => r.Result).SingleAsync()).Result!.TrajectoryPath!;
    Assert.Contains("Read task.md", await File.ReadAllTextAsync(path));
    if (!OperatingSystem.IsWindows())
    {
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }
  }
}
