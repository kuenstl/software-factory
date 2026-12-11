using Factory.Core.Configuration;
using Factory.Tests.Support;

namespace Factory.Tests.Configuration;

/// <summary>REQ-010 AC10, ADR-0051: the Jira issue type picks the run type of a plan.</summary>
public sealed class RunTypeChooserTests : IDisposable
{
  private readonly FactoryConfigCopy _copy = new();

  public void Dispose() => _copy.Dispose();

  [Theory]
  [InlineData("Story", "implement-ticket")]
  [InlineData("Bug", "fix-bug")]
  [InlineData("bug", "fix-bug")]
  [InlineData(" Tech Debt ", "refactor")]
  [InlineData("Test", "add-tests")]
  [InlineData("Flaky Test", "fix-flaky-test")]
  public async Task For_WhenARunTypeListsTheIssueType_ShouldPickIt(string issueType, string runType) =>
    Assert.Equal(runType, RunTypeChooser.For(issueType, (await _copy.LoadAsync()).RequireValid()));

  [Theory]
  [InlineData("Epic")]
  [InlineData("")]
  [InlineData(null)]
  public async Task For_WhenNoRunTypeListsTheIssueType_ShouldPickTheDefaultRunType(string? issueType) =>
    Assert.Equal("implement-ticket", RunTypeChooser.For(issueType, (await _copy.LoadAsync()).RequireValid()));

  [Fact]
  public async Task For_WhenThereIsNoDefaultRunType_ShouldPickTheFirstRunTypeAPlanCanStart()
  {
    _copy.Replace("run-types.yaml", "defaultRunType: implement-ticket\n", "");

    Assert.Equal("implement-ticket", RunTypeChooser.For("Epic", (await _copy.LoadAsync()).RequireValid()));
  }

  [Fact]
  public async Task Planned_WhenLoaded_ShouldLeaveOutReportRunTypes()
  {
    var names = RunTypeChooser.Planned((await _copy.LoadAsync()).RequireValid()).Select(t => t.Name).ToList();

    Assert.Equal(["implement-ticket", "add-tests", "fix-flaky-test", "refactor", "fix-bug"], names);
  }

  [Fact]
  public async Task LoadAsync_WhenTwoRunTypesListOneIssueType_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "issueTypes: [Test]", "issueTypes: [test, Bug]");

    var problems = (await _copy.LoadAsync()).Problems;

    Assert.Contains(problems, p => p.Message == "issue type Bug is listed by both add-tests and fix-bug");
  }

  [Fact]
  public async Task For_WhenAReportRunTypeListsTheIssueType_ShouldIgnoreIt()
  {
    _copy.Replace("run-types.yaml", "  triage:\n", "  triage:\n    issueTypes: [Question]\n");

    Assert.Equal("implement-ticket", RunTypeChooser.For("Question", (await _copy.LoadAsync()).RequireValid()));
  }

  [Fact]
  public async Task LoadAsync_WhenTheDefaultRunTypeIsUnknown_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "defaultRunType: implement-ticket", "defaultRunType: deploy");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.StartsWith("defaultRunType 'deploy' is not one of", problem.Message);
  }

  [Fact]
  public async Task For_WhenTheDefaultRunTypeIsAReportRunType_ShouldPickTheFirstRunTypeAPlanCanStart()
  {
    _copy.Replace("run-types.yaml", "defaultRunType: implement-ticket", "defaultRunType: triage");

    Assert.Equal("implement-ticket", RunTypeChooser.For("Epic", (await _copy.LoadAsync()).RequireValid()));
  }

  [Fact]
  public async Task LoadAsync_WhenARunTypeListsAnEmptyIssueType_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "issueTypes: [Test]", "issueTypes: [\"\"]");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("run type add-tests: an issue type is empty", problem.Message);
  }
}
