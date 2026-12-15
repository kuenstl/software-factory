using Factory.Core;
using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-002 AC35 (ADR-mj3n): the checks against today's code in progress, one per refinement, one at a time.</summary>
public sealed class ScenarioCheckRunsTests
{
  private readonly ChangeFeed _feed = new();
  private readonly ScenarioCheckRuns _runs;

  public ScenarioCheckRunsTests() => _runs = new ScenarioCheckRuns(_feed, new FixedTimeProvider(FixedTimeProvider.DefaultNow));

  [Fact]
  public async Task TryBegin_WhenNoCheckRuns_ShouldStartWaitingAndAnnounceTheRefinements()
  {
    using var changes = _feed.Subscribe();

    using var run = _runs.TryBegin(7, "dev", automatic: true, "hash", CancellationToken.None);

    Assert.Equal(new ScenarioCheckRunState(ScenarioCheckStep.Waiting, FixedTimeProvider.DefaultNow, "dev", true, "hash", null), _runs.Of(7));
    Assert.Equal(["refinements"], await FirstBatchAsync(changes));
  }

  [Fact]
  public void TryBegin_WhenACheckOfTheRefinementRuns_ShouldReturnNull()
  {
    using var first = _runs.TryBegin(7, "dev", automatic: false, "hash", CancellationToken.None);

    var second = _runs.TryBegin(7, "dev", automatic: false, "hash", CancellationToken.None);

    Assert.Null(second);
  }

  [Fact]
  public void Step_WhenTheCommitIsKnown_ShouldKeepItInLaterSteps()
  {
    using var run = _runs.TryBegin(7, "dev", automatic: false, "hash", CancellationToken.None)!;

    run.Step(ScenarioCheckStep.Scenarios, "abc123");
    run.Step(ScenarioCheckStep.Scenarios);

    Assert.Equal((ScenarioCheckStep.Scenarios, "abc123"), (_runs.Of(7)!.Step, _runs.Of(7)!.Commit));
  }

  [Fact]
  public void Dispose_WhenTheCheckFailed_ShouldKeepTheReasonUntilTheNextCheck()
  {
    var run = _runs.TryBegin(7, "dev", automatic: false, "hash", CancellationToken.None)!;
    run.Fail("No space left");

    run.Dispose();
    var failure = _runs.FailureOf(7);
    using var next = _runs.TryBegin(7, "dev", automatic: false, "hash", CancellationToken.None);

    Assert.Equal(("No space left", (string?)null), (failure, _runs.FailureOf(7)));
  }

  [Fact]
  public void Cancel_WhenACheckRuns_ShouldCancelItsToken()
  {
    using var run = _runs.TryBegin(7, "dev", automatic: false, "hash", CancellationToken.None)!;

    var cancelled = _runs.Cancel(7);

    Assert.Equal((true, true, true), (cancelled, run.Cancelled, run.Token.IsCancellationRequested));
  }

  [Fact]
  public void Cancel_WhenNoCheckRuns_ShouldReturnFalse() => Assert.False(_runs.Cancel(7));

  [Fact]
  public async Task WaitTurnAsync_WhenAnotherCheckHasTheTurn_ShouldWaitUntilItEnds()
  {
    var first = _runs.TryBegin(1, "dev", automatic: false, "a", CancellationToken.None)!;
    await first.WaitTurnAsync();
    using var second = _runs.TryBegin(2, "dev", automatic: false, "b", CancellationToken.None)!;

    var waiting = second.WaitTurnAsync();
    var waitedBeforeTheFirstEnded = !waiting.IsCompleted;
    first.Dispose();
    await waiting;

    Assert.True(waitedBeforeTheFirstEnded);
  }

  [Theory]
  [InlineData(null, FactoryMode.Demo, false)]
  [InlineData(null, FactoryMode.Production, true)]
  [InlineData(true, FactoryMode.Demo, true)]
  [InlineData(false, FactoryMode.Production, false)]
  public void AutoCheckIn_WhenSetOrUnset_ShouldBeOnInRealModeByDefault(bool? setting, FactoryMode mode, bool expected) =>
    Assert.Equal(expected, new ScenarioOptions { Hidden = true, AutoCheck = setting }.AutoCheckIn(mode));

  [Theory]
  [InlineData(null, FactoryMode.Production)]
  [InlineData(true, FactoryMode.Demo)]
  public void AutoCheckIn_WhenHiddenScenariosAreLeftAtTheirDefault_ShouldBeOff(bool? setting, FactoryMode mode) =>
    Assert.False(new ScenarioOptions { AutoCheck = setting }.AutoCheckIn(mode));

  private static async Task<IReadOnlyList<string>> FirstBatchAsync(ChangeFeed.Subscription changes)
  {
    await foreach (var batch in changes.ReadAllAsync())
    {
      return batch;
    }

    return [];
  }
}
