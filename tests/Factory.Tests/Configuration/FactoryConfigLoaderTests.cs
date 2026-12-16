using Factory.Core.Configuration;
using Factory.Core.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Configuration;

/// <summary>REQ-010: loading and validating factory/. Each test works on its own copy.</summary>
public sealed class FactoryConfigLoaderTests : IDisposable
{
  private readonly FactoryConfigCopy _copy = new();

  public void Dispose() => _copy.Dispose();

  [Fact]
  public async Task LoadAsync_WhenGivenThisRepositorysFolder_ShouldFindNoProblems()
  {
    var result = await new FactoryConfigLoader(new FixedVersion()).LoadAsync(RepositoryRoot.Combine("factory"));

    Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Problems));
  }

  [Fact]
  public async Task LoadAsync_WhenValid_ShouldReadRunTypesWithTheirTemplates()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    var runType = config.RunType("implement-ticket");
    Assert.Equal(("v4", "dotnet test"), (runType.DefaultPromptVersion, runType.TestCommand));
    Assert.Equal(["v1", "v2", "v3", "v4"], runType.PromptTemplates.Keys.Order());
  }

  [Fact]
  public async Task LoadAsync_WhenRunTypeOverridesPartOfTheBudget_ShouldTakeTheRestFromTheDefaults()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    var budget = config.RunType("implement-ticket").Budget;
    Assert.Equal((400_000, 300m, TimeSpan.FromMinutes(45)), (budget.MaxTokens, budget.MaxAiCredits, budget.Timeout));
  }

  [Fact]
  public async Task LoadAsync_WhenABudgetStillHasPremiumRequests_ShouldIgnoreThemAndKeepTheTokenLimit()
  {
    _copy.Replace("budgets.yaml", "  maxAiCredits: 200", "  maxPremiumRequests: 20");
    _copy.Replace("run-types.yaml", "      maxAiCredits: 300", "      maxPremiumRequests: 30");

    var budget = (await _copy.LoadAsync()).RequireValid().RunType("implement-ticket").Budget;

    Assert.Equal((400_000, (decimal?)null), (budget.MaxTokens, budget.MaxAiCredits));
  }

  [Fact]
  public async Task LoadAsync_WhenValid_ShouldReadTheNightWindowAndRiskZones()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.Equal((new TimeOnly(22, 0), new TimeOnly(6, 0), ZoneTier.High), (config.Budgets.Night.Start, config.Budgets.Night.End, config.RiskZones[0].Tier));
  }

  [Fact]
  public async Task LoadAsync_WhenWaitForSharedFilesIsTrue_ShouldTurnTheFileLanesOn()
  {
    Assert.False((await _copy.LoadAsync()).RequireValid().Budgets.Night.WaitForSharedFiles);
    _copy.Replace("budgets.yaml", "waitForSharedFiles: false", "waitForSharedFiles: true");

    Assert.True((await _copy.LoadAsync()).RequireValid().Budgets.Night.WaitForSharedFiles);
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeSetsNoToolCallLimits_ShouldTakeThemFromTheDefaults()
  {
    var budget = (await _copy.LoadAsync()).RequireValid().RunType("implement-ticket").Budget;

    Assert.Equal((400, 3), (budget.MaxToolCalls, budget.RepeatsWithoutChange));
  }

  [Fact]
  public async Task LoadAsync_WhenRepeatsWithoutChangeIsOne_ShouldReportAProblem()
  {
    _copy.Replace("budgets.yaml", "repeatsWithoutChange: 3", "repeatsWithoutChange: 1");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Contains("defaultRunBudget.repeatsWithoutChange must be at least 2", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenValid_ShouldRecordTheConfigurationVersion()
  {
    Assert.Equal(FixedVersion.Commit, (await _copy.LoadAsync()).RequireValid().Version);
  }

  [Fact]
  public async Task LoadAsync_WhenRequiredFileIsMissing_ShouldNameIt()
  {
    File.Delete(_copy.PathOf("budgets.yaml"));
    File.Delete(_copy.PathOf("review/reviewer.md"));

    var problems = (await _copy.LoadAsync()).Problems;

    Assert.Equal(["budgets.yaml", "review/reviewer.md"], problems.Where(p => p.Message == "required file is missing").Select(p => p.File).Order());
  }

  [Fact]
  public async Task LoadAsync_WhenYamlHasASyntaxError_ShouldNameFileAndLine()
  {
    _copy.Write("budgets.yaml", "night:\n  start: \"22:00\"\n  end: [unclosed\n");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal(("budgets.yaml", 3), (problem.File, problem.Line));
  }

  [Fact]
  public async Task LoadAsync_WhenAKeyIsMisspelled_ShouldReportIt()
  {
    _copy.Replace("budgets.yaml", "maxParallelRuns: 2", "maxParalelRuns: 2");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("budgets.yaml", problem.File);
  }

  [Theory]
  [InlineData("budgets.yaml", "maxParallelRuns: 2", "maxParalelRuns: 2", "unknown key 'maxParalelRuns' under night")]
  [InlineData("budgets.yaml", "defaultRunBudget:", "defaultBudget:", "unknown key 'defaultBudget'")]
  [InlineData("run-types.yaml", "    maxPatchLines: 600", "    maxPatchLine: 600", "unknown key 'maxPatchLine' in a run type")]
  [InlineData("risk-zones.yaml", "    reason: Production code.", "    reasons: Production code.", "unknown key 'reasons' in a zone")]
  public async Task LoadAsync_WhenAKeyIsMisspelled_ShouldNameTheKeyAndWhereItIs(string file, string oldText, string newText, string message)
  {
    _copy.Replace(file, oldText, newText);

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal((file, message), (problem.File, problem.Message));
  }

  [Fact]
  public async Task LoadAsync_WhenTierIsUnknown_ShouldReportTheZone()
  {
    _copy.BreakFirstZoneTier();

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal(("risk-zones.yaml", "zone 1: tier \"critical\" must be high, medium or low"), (problem.File, problem.Message));
  }

  [Fact]
  public async Task LoadAsync_WhenTierIsANumber_ShouldReportIt()
  {
    _copy.Replace("risk-zones.yaml", "tier: high", "tier: 2");

    Assert.Contains((await _copy.LoadAsync()).Problems, p => p.Message.Contains("tier \"2\""));
  }

  [Fact]
  public async Task LoadAsync_WhenPromptFolderIsMissing_ShouldReportTheRunType()
  {
    _copy.Replace("run-types.yaml", "prompt: add-tests", "prompt: add-more-tests");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("run type add-tests: prompt folder prompts/add-more-tests does not exist", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenPromptPointsOutsideFactory_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "prompt: add-tests", "prompt: ../../etc");

    Assert.Contains((await _copy.LoadAsync()).Problems, p => p.Message.Contains("prompt folder prompts/../../etc does not exist"));
  }

  [Fact]
  public async Task LoadAsync_WhenDefaultPromptVersionIsMissing_ShouldListTheVersionsThatExist()
  {
    _copy.Replace("run-types.yaml", "defaultPromptVersion: v4", "defaultPromptVersion: v5");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("run type implement-ticket: defaultPromptVersion 'v5' is not one of v1, v2, v3, v4", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeNamesNoAutonomy_ShouldDefaultToPullRequest()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.Equal(Autonomy.PullRequest, config.RunType("implement-ticket").Autonomy);
  }

  [Theory]
  [InlineData("report", Autonomy.Report)]
  [InlineData("branch", Autonomy.Branch)]
  [InlineData("pull-request", Autonomy.PullRequest)]
  public async Task LoadAsync_WhenARunTypeNamesAnAutonomy_ShouldReadIt(string text, Autonomy level)
  {
    _copy.Replace("run-types.yaml", "  add-tests:\n", $"  add-tests:\n    autonomy: {text}\n");

    Assert.Equal(level, (await _copy.LoadAsync()).RequireValid().RunType("add-tests").Autonomy);
  }

  [Fact]
  public async Task LoadAsync_WhenTheAutonomyIsUnknown_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "  add-tests:\n", "  add-tests:\n    autonomy: merge\n");

    var problems = (await _copy.LoadAsync()).Problems;

    Assert.Contains(problems, p => p.Message.Contains("autonomy 'merge' is not one of report, branch, pull-request"));
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeNamesNoVerifyFailToPass_ShouldNotVerifyIt()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.False(config.RunType("implement-ticket").VerifyFailToPass);
    Assert.True(config.RunType("fix-bug").VerifyFailToPass);
  }

  [Fact]
  public async Task LoadAsync_WhenAReportRunTypeVerifiesFailToPass_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "  triage:\n", "  triage:\n    verifyFailToPass: true\n");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("run type triage: verifyFailToPass needs a verified run; autonomy report verifies nothing", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeNamesNoVerifyPassToPass_ShouldNotVerifyIt()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.False(config.RunType("implement-ticket").VerifyPassToPass);
    Assert.True(config.RunType("refactor").VerifyPassToPass);
    Assert.Contains("skills/characterisation-tests.md", config.RunType("refactor").Skills);
  }

  [Fact]
  public async Task LoadAsync_WhenAReportRunTypeVerifiesPassToPass_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "  triage:\n", "  triage:\n    verifyPassToPass: true\n");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("run type triage: verifyPassToPass needs a verified run; autonomy report verifies nothing", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeVerifiesPassToPassAndFailToPass_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "    verifyPassToPass: true\n", "    verifyPassToPass: true\n    verifyFailToPass: true\n");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.StartsWith("run type refactor: verifyPassToPass and verifyFailToPass exclude each other", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenRunTypesAskForMutationTesting_ShouldReadItsThreshold()
  {
    // REQ-bgg8 AC6, AC7: the team's run types ask for it; the others do not.
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.Equal(new MutationSettings(60), config.RunType("implement-ticket").Mutation);
    Assert.Equal(new MutationSettings(60), config.RunType("fix-bug").Mutation);
    Assert.Null(config.RunType("add-tests").Mutation);
    Assert.Contains("skills/property-tests.md", config.RunType("implement-ticket").Skills);
  }

  [Fact]
  public async Task LoadAsync_WhenMutationTestingHasNoThreshold_ShouldRunItWithoutAFlag()
  {
    _copy.Replace("run-types.yaml", "    mutationTesting: true\n    mutationThreshold: 60\n", "    mutationTesting: true\n");

    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.Equal(new MutationSettings(null), config.RunType("implement-ticket").Mutation);
  }

  [Fact]
  public async Task LoadAsync_WhenAReportRunTypeAsksForMutationTesting_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "  triage:\n", "  triage:\n    mutationTesting: true\n");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("run type triage: mutationTesting needs a verified run; autonomy report verifies nothing", problem.Message);
  }

  [Theory]
  [InlineData("    mutationTesting: true\n    mutationThreshold: 0\n", "mutationThreshold 0 must be a percentage from 1 to 100")]
  [InlineData("    mutationTesting: true\n    mutationThreshold: 101\n", "mutationThreshold 101 must be a percentage from 1 to 100")]
  [InlineData("    mutationThreshold: 60\n", "mutationThreshold needs mutationTesting: true")]
  public async Task LoadAsync_WhenTheMutationThresholdIsWrong_ShouldReportIt(string keys, string message)
  {
    _copy.Replace("run-types.yaml", "  add-tests:\n", "  add-tests:\n" + keys);

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("run type add-tests: " + message, problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeNamesNoModel_ShouldLeaveItToTheExecutor()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.All(config.RunTypes.Values, r => Assert.Null(r.Model));
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeNamesAModel_ShouldReadIt()
  {
    _copy.Replace("run-types.yaml", "  add-tests:\n", "  add-tests:\n    model: small-model-1\n");

    Assert.Equal("small-model-1", (await _copy.LoadAsync()).RequireValid().RunType("add-tests").Model);
  }

  [Theory]
  [InlineData("\"\"")]
  [InlineData("\"two words\"")]
  public async Task LoadAsync_WhenTheModelIsNotAModelId_ShouldReportIt(string model)
  {
    _copy.Replace("run-types.yaml", "  add-tests:\n", $"  add-tests:\n    model: {model}\n");

    var problems = (await _copy.LoadAsync()).Problems;

    Assert.Contains(problems, p => p.Message.StartsWith("run type add-tests: model", StringComparison.Ordinal) && p.Message.EndsWith("must be a model id without spaces", StringComparison.Ordinal));
  }

  [Fact]
  public async Task LoadAsync_WhenSkillIsMissing_ShouldReportIt()
  {
    File.Delete(_copy.PathOf("skills/csharp-conventions.md"));

    var problems = (await _copy.LoadAsync()).Problems;

    // One problem per run type that lists the skill: every run type but factory-retrospective.
    Assert.Equal(8, problems.Count(p => p.Message.EndsWith("skill skills/csharp-conventions.md does not exist under skills/", StringComparison.Ordinal)));
  }

  [Theory]
  [InlineData("maxRunsPerNight: 12", "maxRunsPerNight: 0", "night.maxRunsPerNight must be greater than 0 (is 0)")]
  [InlineData("timeoutMinutes: 40", "timeoutMinutes: -5", "defaultRunBudget.timeoutMinutes must be greater than 0 (is -5)")]
  [InlineData("maxAiCredits: 200", "maxAiCredits: -0.5", "defaultRunBudget.maxAiCredits must be greater than 0 (is -0.5)")]
  [InlineData("start: \"22:00\"", "start: \"10pm\"", "night.start \"10pm\" must be a time HH:mm")]
  public async Task LoadAsync_WhenABudgetValueIsInvalid_ShouldReportIt(string oldText, string newText, string message)
  {
    _copy.Replace("budgets.yaml", oldText, newText);

    Assert.Contains((await _copy.LoadAsync()).Problems, p => p.File == "budgets.yaml" && p.Message == message);
  }

  [Fact]
  public async Task LoadAsync_WhenTemplateLacksASection_ShouldNameTemplateAndSection()
  {
    _copy.Replace("prompts/implement-ticket/v2.md", "## When blocked", "## If stuck");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal(("prompts/implement-ticket/v2.md", "missing section \"## When blocked\""), (problem.File, problem.Message));
  }

  [Fact]
  public async Task LoadAsync_WhenTemplateUsesAnUnknownPlaceholder_ShouldReportIt()
  {
    _copy.Replace("prompts/add-tests/v1.md", "{{spec}}", "{{specification}}");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("unknown placeholder {{specification}}", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenSeveralFilesAreWrong_ShouldReportEveryProblemAtOnce()
  {
    _copy.Replace("run-types.yaml", "prompt: add-tests", "prompt: nope");
    _copy.BreakFirstZoneTier();
    _copy.Replace("prompts/implement-ticket/v2.md", "## When blocked", "## If stuck");

    var result = await _copy.LoadAsync();

    Assert.Equal(["prompts/implement-ticket/v2.md", "risk-zones.yaml", "run-types.yaml"], result.Problems.Select(p => p.File).Distinct().Order());
    Assert.Null(result.Config);
  }

  [Fact]
  public async Task LoadAsync_WhenAFileChangesBetweenLoads_ShouldReadTheNewContent()
  {
    var before = (await _copy.LoadAsync()).RequireValid();
    _copy.Replace("run-types.yaml", "defaultPromptVersion: v4", "defaultPromptVersion: v1");

    var after = (await _copy.LoadAsync()).RequireValid();

    Assert.Equal(("v4", "v1"), (before.RunType("implement-ticket").DefaultPromptVersion, after.RunType("implement-ticket").DefaultPromptVersion));
  }

  [Fact]
  public async Task RequireValid_WhenThereAreProblems_ShouldThrowListingThem()
  {
    _copy.BreakFirstZoneTier();

    var result = await _copy.LoadAsync();

    var error = Assert.Throws<InvalidFactoryConfigException>(() => result.RequireValid());

    Assert.Contains("risk-zones.yaml: zone 1", error.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenTheFolderDoesNotExist_ShouldSaySo()
  {
    var missing = _copy.PathOf("nope");

    var problem = Assert.Single((await new FactoryConfigLoader(new FixedVersion()).LoadAsync(missing)).Problems);

    Assert.Equal($"folder {missing} does not exist", problem.Message);
  }

  [Theory]
  [InlineData("budgets.yaml", "", "file is empty")]
  [InlineData("budgets.yaml", "defaultRunBudget:\n  timeoutMinutes: 40\n", "night is missing")]
  [InlineData("budgets.yaml", "night:\n  start: \"22:00\"\n  end: \"06:00\"\n  maxRunsPerNight: 12\n  maxParallelRuns: 2\n", "defaultRunBudget is missing")]
  [InlineData("run-types.yaml", "runTypes: {}\n", "runTypes must name at least one run type")]
  [InlineData("run-types.yaml", "runTypes:\n  implement-ticket:\n", "run type implement-ticket: has no settings")]
  public async Task LoadAsync_WhenAFileLacksASection_ShouldReportIt(string file, string content, string message)
  {
    _copy.Write(file, content);

    Assert.Contains((await _copy.LoadAsync()).Problems, p => p.File == file && p.Message == message);
  }

  [Theory]
  [InlineData("run-types.yaml", "  add-tests:\n", "  Add_Tests:\n", "run type Add_Tests: name must be lower-case letters, digits and hyphens")]
  [InlineData("run-types.yaml", "    prompt: add-tests\n", "", "run type add-tests: prompt is missing")]
  [InlineData("run-types.yaml", "testCommand: dotnet test", "testCommand: \"\"", "run type add-tests: testCommand is missing")]
  [InlineData("run-types.yaml", "maxPatchLines: 400", "maxPatchLines:", "run type add-tests: maxPatchLines is missing")]
  [InlineData("budgets.yaml", "  maxParallelRuns: 2\n", "", "night.maxParallelRuns is missing")]
  [InlineData("risk-zones.yaml", "- paths: [\"tests/**\", \"docs/**\", \"**/*.md\"]", "- paths: []", "zone 5: paths must list at least one glob")]
  [InlineData("risk-zones.yaml", "autoPost: []", "autoPost: [urgent]", "autoPost: \"urgent\" must be high, medium or low")]
  [InlineData("sub-issues.yaml", "from: plan-tasks", "from: tasks", "from: \"tasks\" must be plan-tasks, rules or none")]
  [InlineData("sub-issues.yaml", "minTasks: 2", "minTasks: 0", "minTasks must be positive, not 0")]
  [InlineData("planning-tools.yaml", "allowedTools: [read]", "allowedTools: [read, write]", "allowedTools: the planning agent never writes; remove \"write\"")]
  [InlineData("planning-tools.yaml", "allowedTools: [read]", "allowedTools: [read, url]", "allowedTools: \"url\" must be read or shell(<command>)")]
  [InlineData("planning-tools.yaml", "allowedTools: [read]", "allowedTools: [read, \"shell()\"]", "allowedTools: \"shell()\" must be read or shell(<command>)")]
  [InlineData("planning-tools.yaml", "allowedTools: [read]", "allowedTools: [read, shell]", "allowedTools: the planning agent runs in the orchestrator's source mirror, so it may not run every command; name each one as shell(<command>), e.g. \"shell(dotnet build)\"")]
  [InlineData("planning-tools.yaml", "allowedTools: [read]", "allowedTools: [read, \" shell \"]", "allowedTools: the planning agent runs in the orchestrator's source mirror, so it may not run every command; name each one as shell(<command>), e.g. \"shell(dotnet build)\"")]
  [InlineData("planning-tools.yaml", "deniedTools: []", "deniedTools: [network]", "deniedTools: \"network\" must be read, write, url, shell or shell(<command>)")]
  public async Task LoadAsync_WhenAValueIsMissingOrWrong_ShouldReportIt(string file, string oldText, string newText, string message)
  {
    _copy.Replace(file, oldText, newText);

    var result = await _copy.LoadAsync();

    Assert.Contains(result.Problems, p => p.File == file && p.Message == message);
    Assert.Null(result.Config);
  }

  [Fact]
  public async Task LoadAsync_WhenAPromptFolderHasNoTemplate_ShouldSaySo()
  {
    Directory.CreateDirectory(_copy.PathOf("prompts/empty"));
    _copy.Replace("run-types.yaml", "prompt: add-tests", "prompt: empty");

    Assert.Contains((await _copy.LoadAsync()).Problems, p => p.Message == "run type add-tests: prompts/empty has no template v1.md, v2.md, …");
  }

  [Fact]
  public async Task LoadAsync_WhenAutoPostNamesATier_ShouldReadIt()
  {
    _copy.Replace("risk-zones.yaml", "autoPost: []", "autoPost: [High]");

    Assert.Equal([ZoneTier.High], (await _copy.LoadAsync()).RequireValid().AutoPost);
  }

  [Fact]
  public async Task LoadAsync_WhenThereIsNoSubIssuesFile_ShouldWriteOnePerTaskForTwoTasksOrMore()
  {
    // REQ-010 AC11 (ADR-d6mj): the file is optional.
    File.Delete(_copy.PathOf("sub-issues.yaml"));

    Assert.Equal(new SubIssuesConfig(SubIssueSource.PlanTasks, 2), (await _copy.LoadAsync()).RequireValid().SubIssueRules);
  }

  [Theory]
  [InlineData("rules", SubIssueSource.Rules)]
  [InlineData("none", SubIssueSource.None)]
  public async Task LoadAsync_WhenSubIssuesNameASourceAndMinTasks_ShouldReadThem(string from, SubIssueSource source)
  {
    _copy.Write("sub-issues.yaml", $"from: {from}\nminTasks: 3\n");

    Assert.Equal(new SubIssuesConfig(source, 3), (await _copy.LoadAsync()).RequireValid().SubIssueRules);
  }

  [Fact]
  public async Task LoadAsync_WhenThereIsNoPlanningToolsFile_ShouldLetThePlannerOnlyRead()
  {
    // REQ-010 AC12 (ADR-zw5m): the file is optional.
    File.Delete(_copy.PathOf("planning-tools.yaml"));

    var tools = (await _copy.LoadAsync()).RequireValid().PlanningTools;

    Assert.Equal(["read"], tools.AllowedTools);
    Assert.Empty(tools.DeniedTools);
  }

  [Fact]
  public async Task LoadAsync_WhenPlanningToolsNameShellCommands_ShouldReadThem()
  {
    _copy.Write("planning-tools.yaml", "allowedTools: [read, \"shell(dotnet build)\"]\ndeniedTools: [url, write, \"shell(dotnet build --no-restore)\"]\n");

    var tools = (await _copy.LoadAsync()).RequireValid().PlanningTools;

    Assert.Equal(["read", "shell(dotnet build)"], tools.AllowedTools);
    Assert.Equal(["url", "write", "shell(dotnet build --no-restore)"], tools.DeniedTools);
  }

  [Fact]
  public async Task LoadAsync_WhenPlanningToolsOnlyDenyTools_ShouldStillLetThePlannerRead()
  {
    _copy.Write("planning-tools.yaml", "deniedTools: [shell]\n");

    Assert.Equal(["read"], (await _copy.LoadAsync()).RequireValid().PlanningTools.AllowedTools);
  }
}
