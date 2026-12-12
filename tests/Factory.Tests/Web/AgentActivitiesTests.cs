using System.Net;
using System.Net.Http.Json;
using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Executors.Fake;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-002 AC28, ADR-0080: while the agent works, the chat reads what it is doing.</summary>
public sealed class AgentActivitiesTests : IDisposable
{
  private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
  private readonly GatedAgent _agent = new();
  private readonly DemoHarness _demo;

  public AgentActivitiesTests() =>
    _demo = new DemoHarness(new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(_agent) });

  public void Dispose() => _demo.Dispose();

  [Fact]
  public void Follow_WhileTheRequestRuns_ShouldReportItsStepAndToolUsesThenNone()
  {
    var activities = new AgentActivities(new FixedTimeProvider());

    using (activities.Follow("turn-1"))
    {
      Assert.Equal(("Thinking", (string?)null, 0), Parts(activities.Of("turn-1")!));
      activities.Step("Reading the code");
      activities.Details!.Report("Reading src/Thermostat.cs");
      activities.Details!.Report("Searching the code");
      Assert.Equal(("Reading the code", (string?)"Searching the code", 2), Parts(activities.Of("turn-1")!));
      activities.Step("Writing the rules");
      Assert.Equal(("Writing the rules", (string?)null, 2), Parts(activities.Of("turn-1")!));
    }

    Assert.Null(activities.Of("turn-1"));
  }

  [Fact]
  public void Step_WhenNoRequestIsFollowed_ShouldReportNothing()
  {
    var activities = new AgentActivities(new FixedTimeProvider());

    activities.Step("Reading the code");

    Assert.Null(activities.Details);
    Assert.Null(activities.Of("turn-1"));
  }

  [Fact]
  public async Task Follow_WhenTheKeyIsFollowedAlready_ShouldLeaveTheFirstRequestAlone()
  {
    var activities = new AgentActivities(new FixedTimeProvider());
    using var first = activities.Follow("turn-1");
    activities.Step("Reading the code");

    // A second request of its own (another async flow) under the same key.
    await Task.Run(() =>
    {
      using var second = activities.Follow("turn-1");
      activities.Step("Writing the rules");
    });

    Assert.Equal("Reading the code", activities.Of("turn-1")!.Step);
  }

  [Fact]
  public void Details_WhenTheTextIsLong_ShouldCutItToOneShortLine()
  {
    var activities = new AgentActivities(new FixedTimeProvider());
    using var followed = activities.Follow("turn-1");

    activities.Details!.Report("Reading " + new string('a', 300) + "\nnext line");

    var detail = activities.Of("turn-1")!.Detail!;
    Assert.Equal(AgentActivities.MaxText, detail.Length);
    Assert.EndsWith("…", detail, StringComparison.Ordinal);
    Assert.DoesNotContain('\n', detail);
  }

  [Theory]
  [InlineData("0f3a9c", true)]
  [InlineData("turn-1", true)]
  [InlineData("", false)]
  [InlineData("a/b", false)]
  [InlineData("ä", false)]
  public void IsKey_WhenGivenAKey_ShouldAcceptOnlyShortAsciiWords(string key, bool expected) =>
    Assert.Equal(expected, AgentActivities.IsKey(key));

  [Fact]
  public void IsKey_WhenTheKeyIsLongerThan64_ShouldRefuseIt() => Assert.False(AgentActivities.IsKey(new string('a', 65)));

  [Fact]
  public async Task Start_WhileTheAgentReadsTheCode_ShouldShowItUnderTheKeyThenNothing()
  {
    var start = SendAsync("/api/refinements/ACME-101/start", "turn-1");
    await _agent.ResearchStarted.Task.WaitAsync(Patience);

    var activity = await _demo.App.CreateClient().GetFromJsonAsync<AgentActivityDto>("/api/refinements/activity/turn-1", WebApiSteps.Json);
    Assert.Equal(("Reading the code", "Reading tests/Acme.Thermostat.Tests/ThermostatTests.cs", 2), (activity!.Step, activity.Detail, activity.Actions));

    _agent.Continue.SetResult();
    Assert.Equal(HttpStatusCode.OK, (await start.WaitAsync(Patience)).StatusCode);
    Assert.Equal(HttpStatusCode.NoContent, (await _demo.App.CreateClient().GetAsync("/api/refinements/activity/turn-1")).StatusCode);
  }

  [Fact]
  public async Task Activity_WhenTheKeyIsMalformed_ShouldBeNoContent() =>
    Assert.Equal(HttpStatusCode.NoContent, (await _demo.App.CreateClient().GetAsync("/api/refinements/activity/not%20a%20key")).StatusCode);

  [Theory]
  [InlineData(RefinementStep.Idea, null, "Thinking about the next question")]
  [InlineData(RefinementStep.Rules, null, "Writing the rules")]
  [InlineData(RefinementStep.Examples, "Night setback", "Writing the examples for “Night setback”")]
  [InlineData(RefinementStep.Examples, null, "Writing the examples")]
  public void StepOf_WhenTheAgentWritesATurn_ShouldSayWhatFor(RefinementStep step, string? rule, string expected) =>
    Assert.Equal(expected, RefinementService.StepOf(step, rule));

  private static (string, string?, int) Parts(AgentActivityState state) => (state.Step, state.Detail, state.Actions);

  private Task<HttpResponseMessage> SendAsync(string path, string key)
  {
    var request = new HttpRequestMessage(HttpMethod.Post, path);
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    request.Headers.Add(AgentActivities.Header, key);
    return _demo.App.CreateClient().SendAsync(request);
  }

  /// <summary>The demo agent, held inside the code research until the test lets it go on.</summary>
  private sealed class GatedAgent : IRefinementAgent
  {
    private readonly DemoRefinementAgent _demo = new();

    public TaskCompletionSource ResearchStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default) => _demo.NextAsync(prompt, ct);

    public async Task<CodeResearch> ResearchAsync(RefinementPrompt prompt, CancellationToken ct = default)
    {
      var research = await _demo.ResearchAsync(prompt, ct);
      ResearchStarted.TrySetResult();
      await Continue.Task.WaitAsync(ct);
      return research;
    }
  }
}
