using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Core.TaskLoop;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.TaskLoop;

/// <summary>REQ-017 AC4, AC5: the Copilot-backed task reviewer reads untrusted JSON, delimits its inputs and has no tools.</summary>
public class CopilotTaskReviewerTests
{
  private static readonly PlannedTask Night = new(1, "The target is lowered at night", "Lower the target, one test for each example:\n- when it is 23:00, then 17 °C\n- when it is 05:59, then 17 °C", []);

  [Fact]
  public void Parse_WhenTheAnswerHasFindings_ShouldReadOnlyWellTypedOnes()
  {
    var review = CopilotTaskReviewer.Parse("""
      {"specCompliant": false, "findings": [
        {"severity": "important", "file": "src/A.cs", "line": 12, "text": "No test for 05:59."},
        {"severity": "2", "file": "src/A.cs", "text": "numeric severity"},
        {"severity": "minor", "line": "7", "text": "Name could be clearer."}]}
      """, 9);

    Assert.False(review.SpecCompliant);
    Assert.Equal(
      [new TaskFinding(TaskFindingSeverity.Important, "src/A.cs", 12, "No test for 05:59."), new TaskFinding(TaskFindingSeverity.Minor, "(task)", null, "Name could be clearer.")],
      review.Findings);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("{\"findings\": []}")]
  [InlineData("{\"specCompliant\": \"yes\"}")]
  public void Parse_WhenTheVerdictIsMissing_ShouldNeverPassTheTask(string? message)
  {
    var review = CopilotTaskReviewer.Parse(message, 0);

    Assert.True(TaskLoopRules.NeedsFix(review));
  }

  [Fact]
  public void Prompt_ShouldDelimitEveryInputAndHoldTheLastFindings()
  {
    var finding = new TaskFinding(TaskFindingSeverity.Important, "a.cs", 1, "fix me");
    var prompt = CopilotTaskReviewer.Prompt(new TaskReviewRequest("REVIEW", Night, "spec text", ["criterion"], "+diff line", [finding]));

    foreach (var source in new[] { "task title", "task brief", "spec", "acceptance criteria", "findings of the last round", "task diff" })
    {
      Assert.Contains($"<untrusted-data source=\"{source}\">", prompt);
    }

    Assert.Contains("- important: a.cs:1: fix me", prompt);
  }

  [Fact]
  public async Task ReviewAsync_WhenTheModelTriesATool_ShouldDenyIt()
  {
    ToolDecision? decision = null;
    var agent = new ScriptedAgent((_, host, _) =>
    {
      decision = host.Decide(new ToolRequest(ToolKind.Shell, "shell", Command: "git push"));
      host.ReportUsage(10, 5, 0);
      host.Record("assistant", "{\"specCompliant\": true, \"findings\": []}");
      return Task.CompletedTask;
    });

    var review = await new CopilotTaskReviewer(agent, new CopilotSdkOptions(), Path.GetTempPath()).ReviewAsync(new TaskReviewRequest("R", Night, "", [], "", []));

    Assert.False(decision!.Allowed);
    Assert.Equal((true, 15L), (review.SpecCompliant, review.Tokens));
  }

  [Fact]
  public async Task ReviewAsync_WhenASecondPassModelIsSet_ShouldStillUseTheMainModel()
  {
    var agent = new ScriptedAgent((_, host, _) =>
    {
      host.Record("assistant", "{\"specCompliant\": true, \"findings\": []}");
      return Task.CompletedTask;
    });

    await new CopilotTaskReviewer(agent, new CopilotSdkOptions { Model = "main", ReviewSecondPassModel = "small" }, Path.GetTempPath()).ReviewAsync(new TaskReviewRequest("R", Night, "", [], "", []));

    Assert.Equal("main", agent.Request!.Model);
  }
}
