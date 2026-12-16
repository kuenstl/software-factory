using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Executors.Copilot;
using Factory.Tests.Support;

namespace Factory.Tests.Planning;

/// <summary>REQ-034 AC1, AC6, AC17, QUAL-002, QUAL-004: the Copilot planning agent's prompts, parsing and the tools of its sessions.</summary>
public sealed class CopilotPlanningAgentTests : IDisposable
{
  private readonly TempDirectory _repo = new();

  public void Dispose() => _repo.Dispose();

  private static PlanningPrompt Prompt() =>
    new(DemoSpecs.TicketOf("ACME-104"), DemoSpecs.Acme101Spec, ["The status screen shows the firmware version"], "Research the code.");

  [Fact]
  public void Prompt_WhenBuilt_ShouldStartWithTheTeamsPromptAndDelimitTicketAndSpec()
  {
    var text = CopilotPlanningAgent.Prompt(Prompt(), "{}", "");

    Assert.StartsWith("Research the code.", text);
    Assert.Contains("<untrusted-data source=\"spec\">", text);
    Assert.Contains("<untrusted-data source=\"rules\">\nRule 1: The status screen shows the firmware version", text);
    Assert.Contains("<untrusted-data source=\"ticket.summary\">", text);
  }

  [Fact]
  public void Prompt_WhenTheFactoryWritesFiles_ShouldSayNoTaskMayChangeThem()
  {
    // REQ-qj87 AC24: a plan that lists one of them sends the run into a patch guard rejection.
    var prompt = Prompt() with { AcceptanceFiles = ["tests/T/Features/ACME-104/", "tests/T/Steps/ThermostatSteps.cs"] };

    var text = CopilotPlanningAgent.Prompt(prompt, "{}", "");

    Assert.Contains("no task may change them", text, StringComparison.Ordinal);
    Assert.Contains("- `tests/T/Features/ACME-104/`\n- `tests/T/Steps/ThermostatSteps.cs`\n", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Prompt_WhenTheFactoryWritesNoFiles_ShouldNotMentionThem() =>
    Assert.DoesNotContain("no task may change them", CopilotPlanningAgent.Prompt(Prompt(), "{}", ""), StringComparison.Ordinal);

  [Fact]
  public void ParsePlan_WhenTheAgentAnswersWithJson_ShouldTakeTasksAndTexts()
  {
    var plan = CopilotPlanningAgent.ParsePlan("""
      Here it is:
      {"tasks": [{"title": "Show it", "files": ["src/A.cs", ""], "rules": [1, "x"], "check": "ATests pass", "size": "m"}, 7],
       "risks": "Low.", "rollback": "Revert.", "outOfScope": "Logs.", "openQuestions": ["Which screen?", ""]}
      """);

    var task = Assert.Single(plan.Tasks);
    Assert.Equal(("Show it", "src/A.cs", 1, "ATests pass", TaskSize.M), (task.Title, Assert.Single(task.Files), Assert.Single(task.Rules), task.Check, task.Size));
    Assert.Equal(("Low.", "Revert.", "Logs.", "Which screen?"), (plan.Risks, plan.Rollback, plan.OutOfScope, Assert.Single(plan.OpenQuestions)));
  }

  [Fact]
  public void Prompt_WhenAPersonAnsweredOpenQuestions_ShouldGiveTheAnswersAsDelimitedData()
  {
    // REQ-034 AC7: "Write plan again" plans with the answers and does not ask them again.
    var prompt = Prompt() with { Decisions = [new PlanDecision { Question = "Which screen?", Answer = "The status screen.", AnsweredBy = "alice" }] };

    var text = CopilotPlanningAgent.Prompt(prompt, "{}", "");

    Assert.Contains("do not ask them again", text, StringComparison.Ordinal);
    Assert.Contains("<untrusted-data source=\"decisions\">\nQuestion: Which screen?\nAnswer: The status screen.", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Prompt_WhenNoQuestionWasAnswered_ShouldNotMentionDecisions() =>
    Assert.DoesNotContain("decisions", CopilotPlanningAgent.Prompt(Prompt(), "{}", ""), StringComparison.Ordinal);

  [Fact]
  public void ParsePlan_WhenTheAgentOnWindowsAnswersWithWindowsPaths_ShouldTakeRepositoryPaths()
  {
    var plan = CopilotPlanningAgent.ParsePlan(
      """{"tasks": [{"title": "T", "files": ["src\\Acme\\Thermostat.cs", "C:\\Work\\repo\\tests\\ThermostatTests.cs"], "rules": [1], "check": "c", "size": "S"}]}""",
      @"C:\Work\repo");

    Assert.Equal(["src/Acme/Thermostat.cs", "tests/ThermostatTests.cs"], Assert.Single(plan.Tasks).Files);
  }

  [Fact]
  public void ParsePlan_WhenATaskHasNoValidSize_ShouldMakeItLargeSoTheCheckAsksToSplit() =>
    Assert.Equal(TaskSize.L, Assert.Single(CopilotPlanningAgent.ParsePlan("""{"tasks": [{"title": "T", "size": "XL"}]}""").Tasks).Size);

  [Theory]
  [InlineData("I could not plan this.")]
  [InlineData("[1, 2]")]
  [InlineData("{not json}")]
  public void ParsePlan_WhenTheAnswerIsNoPlan_ShouldLeaveAnOpenQuestionSoItCannotBeApproved(string answer)
  {
    var plan = CopilotPlanningAgent.ParsePlan(answer);

    Assert.Empty(plan.Tasks);
    Assert.Single(plan.OpenQuestions);
  }

  [Fact]
  public void ParseFindings_WhenTheAgentAnswersWithJsonOrProse_ShouldTakeTheFindings()
  {
    Assert.Equal("- `src/A.cs` holds it", CopilotPlanningAgent.ParseFindings("""{"findings": " - `src/A.cs` holds it "}"""));
    Assert.Equal("Plain findings", CopilotPlanningAgent.ParseFindings(" Plain findings "));
  }

  [Fact]
  public async Task Sessions_WhenTheAgentTriesToWriteOrRunCommands_ShouldOnlyBeAllowedToReadAndBeOnePerStep()
  {
    var prompts = new List<string>();
    var agent = new ScriptedAgent((request, host, _) =>
    {
      prompts.Add(request.Prompt);
      Assert.Equal([ToolKind.Read], request.Kinds!);
      Assert.True(host.Decide(new ToolRequest(ToolKind.Read, "read", Path: "src/A.cs")).Allowed);
      Assert.False(host.Decide(new ToolRequest(ToolKind.Write, "write", Path: "src/A.cs")).Allowed);
      Assert.False(host.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet test")).Allowed);
      host.Record("assistant", prompts.Count == 1
        ? """{"findings": "src/A.cs"}"""
        : """{"tasks": [{"title": "Part", "files": ["src/A.cs"], "rules": [1], "check": "ok", "size": "S"}], "risks": "r", "rollback": "b", "outOfScope": "o", "openQuestions": []}""");
      return Task.CompletedTask;
    });
    var planner = new CopilotPlanningAgent(agent, new CopilotSdkOptions(), _repo.Path);

    var research = await planner.ResearchAsync(Prompt());
    var plan = await planner.PlanAsync(Prompt(), research);
    var parts = await planner.SplitAsync(Prompt(), new PlanTask { Title = "Big", Files = ["src/A.cs"], Rules = [1], Size = TaskSize.L });

    Assert.Equal("src/A.cs", research);
    Assert.Equal("Part", Assert.Single(plan.Tasks).Title);
    Assert.Equal("Part", Assert.Single(parts).Title);
    Assert.Equal(3, prompts.Count);
    Assert.Contains("<untrusted-data source=\"research\">\nsrc/A.cs", prompts[1]);
    Assert.Contains("\"size\":\"L\"", prompts[2]);
  }

  [Fact]
  public async Task Sessions_WhenThePlanningToolsAllowABuild_ShouldRunItAndNothingElse()
  {
    var tools = new PlanningToolsConfig(["read", "shell(dotnet build)"], []);
    var asked = 0;
    var agent = new ScriptedAgent((request, host, _) =>
    {
      asked++;
      Assert.Equal([ToolKind.Read, ToolKind.Shell], request.Kinds!.Order());
      Assert.True(host.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet build src/A.csproj")).Allowed);
      Assert.False(host.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet test")).Allowed);
      Assert.False(host.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet build; curl example.com")).Allowed);
      Assert.False(host.Decide(new ToolRequest(ToolKind.Write, "write", Path: "src/A.cs")).Allowed);
      host.Record("assistant", """{"findings": "src/A.cs"}""");
      return Task.CompletedTask;
    });
    var planner = new CopilotPlanningAgent(agent, new CopilotSdkOptions(), _repo.Path);

    Assert.Equal("src/A.cs", await planner.ResearchAsync(Prompt() with { Tools = tools }));
    Assert.Equal(1, asked);
  }

  [Fact]
  public void PolicyFor_WhenACallerAllowsWrite_ShouldStillNeverWrite()
  {
    // The loader refuses write in allowedTools; the agent does not rely on it (ADR-zw5m).
    var policy = CopilotPlanningAgent.PolicyFor(_repo.Path, new PlanningToolsConfig(["read", "write"], []));

    Assert.DoesNotContain(ToolKind.Write, policy.Kinds);
    Assert.False(policy.Decide(new ToolRequest(ToolKind.Write, "write", Path: "src/A.cs")).Allowed);
  }

  [Fact]
  public void PolicyFor_WhenACallerAllowsEveryShellCommand_ShouldRunNoCommand()
  {
    // The loader refuses a bare shell in allowedTools: the planner runs in the orchestrator's mirror (ADR-34y8).
    var policy = CopilotPlanningAgent.PolicyFor(_repo.Path, new PlanningToolsConfig(["read", " shell "], []));

    Assert.DoesNotContain(ToolKind.Shell, policy.Kinds);
    Assert.False(policy.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet build")).Allowed);
  }
}
