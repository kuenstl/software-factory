using Factory.Core.Domain;
using Factory.Core.Review;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Review;

public class ReviewersTests
{
  private const string NightRule = "### Rule 1: The target is lowered at night\n\n- Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C\n- Given a target of 20 °C, when it is 05:59, then the effective target is 17 °C\n";

  private static HunkReviewRequest Request(string patchName, int hunk, int pass = 1)
  {
    var (key, version) = patchName.Split('.') is [var k, var v] ? (k, v) : (patchName, null);
    var text = DiffHunks.Parse(FakeExecutor.LoadPatch(key, version)!)[hunk].Text;
    return new HunkReviewRequest(pass, "You review one hunk.", "f", text, "context", NightRule, ["criterion"]);
  }

  [Fact]
  public async Task DemoReviewAsync_WhenNightEndsBeforeTheSpecsLastNightTime_ShouldReportASpecDeviation()
  {
    var review = await new DemoHunkReviewer().ReviewAsync(Request("ACME-101.v1", 0));

    var finding = Assert.Single(review.Findings, f => f.Severity == FindingSeverity.Major);
    Assert.Equal((13, ReviewCategories.SpecDeviation), (finding.Line, finding.Category));
    Assert.Equal(RiskTier.High, review.Tier);
  }

  [Fact]
  public async Task DemoReviewAsync_WhenTheTestsMissTheSpecsLastNightTime_ShouldReportMissingTests()
  {
    var review = await new DemoHunkReviewer().ReviewAsync(Request("ACME-101.v1", 2));

    Assert.Equal(ReviewCategories.MissingTests, Assert.Single(review.Findings).Category);
  }

  [Fact]
  public async Task DemoReviewAsync_WhenThePatchIsCorrect_ShouldOnlyRemarkOnTheConstantInPassOne()
  {
    var first = await new DemoHunkReviewer().ReviewAsync(Request("ACME-101", 0, pass: 1));
    var second = await new DemoHunkReviewer().ReviewAsync(Request("ACME-101", 0, pass: 2));

    Assert.Equal(FindingSeverity.Info, Assert.Single(first.Findings).Severity);
    Assert.Empty(second.Findings);
  }

  [Fact]
  public void CopilotPrompt_WhenSecondPass_ShouldGiveTheSameDataInReverseOrder()
  {
    var first = CopilotHunkReviewer.Prompt(Request("ACME-101", 0, pass: 1));
    var second = CopilotHunkReviewer.Prompt(Request("ACME-101", 0, pass: 2));

    Assert.True(first.IndexOf("source=\"hunk f\"", StringComparison.Ordinal) < first.IndexOf("source=\"acceptance criteria\"", StringComparison.Ordinal));
    Assert.True(second.IndexOf("source=\"hunk f\"", StringComparison.Ordinal) > second.IndexOf("source=\"acceptance criteria\"", StringComparison.Ordinal));
    Assert.Equal(first.Length, second.Length);
  }

  [Fact]
  public async Task CopilotReviewAsync_WhenTheAgentAnswersJson_ShouldReadTierAndValidFindings()
  {
    const string answer = """{"tier":"high","categories":["bug risk","nonsense"],"findings":[{"line":13,"severity":"major","reason":"Ends too early.","category":"spec deviation","confidence":"high"},{"line":0,"severity":"major","reason":"bad line"},{"line":5,"severity":"huge","reason":"bad severity"}]}""";
    var agent = new ScriptedAgent((_, host, _) =>
    {
      host.Record("assistant", "Here it is: " + answer);
      return Task.CompletedTask;
    });

    var review = await new CopilotHunkReviewer(agent, new CopilotSdkOptions(), Path.GetTempPath()).ReviewAsync(Request("ACME-101", 0));

    Assert.Equal(RiskTier.High, review.Tier);
    Assert.Equal(["bug risk"], review.Categories);
    Assert.Equal(new ProposedFinding(13, FindingSeverity.Major, "Ends too early.", ReviewCategories.SpecDeviation), Assert.Single(review.Findings));
  }

  [Fact]
  public async Task CopilotReviewAsync_WhenSecondPassHasItsOwnModel_ShouldUseIt()
  {
    var models = new List<string?>();
    var agent = new ScriptedAgent((request, _, _) =>
    {
      models.Add(request.Model);
      return Task.CompletedTask;
    });
    var reviewer = new CopilotHunkReviewer(agent, new CopilotSdkOptions { Model = "a", ReviewSecondPassModel = "b" }, Path.GetTempPath());

    await reviewer.ReviewAsync(Request("ACME-101", 0, pass: 1));
    await reviewer.ReviewAsync(Request("ACME-101", 0, pass: 2));

    Assert.Equal(["a", "b"], models);
  }

  [Fact]
  public void CopilotParse_WhenTheAnswerIsNotJson_ShouldReturnNothing() =>
    Assert.Equal((null, 0), (CopilotHunkReviewer.Parse("I cannot review this.").Tier, CopilotHunkReviewer.Parse("I cannot review this.").Findings.Count));

  [Theory]
  [InlineData("""{"tier": null, "findings": [{"line": 13, "severity": "major", "reason": "kept"}]}""")]
  [InlineData("""{"tier": 2, "categories": [1, "bug risk"], "findings": [{"line": "12", "severity": "major", "reason": "x"}, {"line": 13, "severity": "major", "reason": "kept"}]}""")]
  [InlineData("""{"tier": "2", "findings": [{"line": 13, "severity": "major", "reason": "kept", "category": 5}, {"line": 14, "severity": 3, "reason": "x"}, {"line": 15, "severity": "major", "reason": null}, 7]}""")]
  public void CopilotParse_WhenValuesHaveTheWrongJsonType_ShouldSkipThemInsteadOfFailing(string answer)
  {
    var review = CopilotHunkReviewer.Parse(answer);

    Assert.Null(review.Tier);
    Assert.Equal("kept", Assert.Single(review.Findings).Reason);
  }

  [Theory]
  [InlineData("""{"findings": [{"line": 3, "severity": "minor", "reason": "r", "confidence": "low"}]}""", FindingConfidence.Low)]
  [InlineData("""{"findings": [{"line": 3, "severity": "minor", "reason": "r", "confidence": "HIGH"}]}""", FindingConfidence.High)]
  [InlineData("""{"findings": [{"line": 3, "severity": "minor", "reason": "r"}]}""", FindingConfidence.Medium)]
  [InlineData("""{"findings": [{"line": 3, "severity": "minor", "reason": "r", "confidence": 0}]}""", FindingConfidence.Medium)]
  [InlineData("""{"findings": [{"line": 3, "severity": "minor", "reason": "r", "confidence": "sure"}]}""", FindingConfidence.Medium)]
  public void CopilotParse_WhenAFindingNamesItsConfidence_ShouldReadItOrCountItAsMedium(string answer, FindingConfidence confidence) =>
    Assert.Equal(confidence, Assert.Single(CopilotHunkReviewer.Parse(answer).Findings).Confidence);

  [Fact]
  public void CopilotParse_WhenTheAnswerIsAJsonArray_ShouldReturnNothing() =>
    Assert.Empty(CopilotHunkReviewer.Parse("[{\"line\": 1}]").Findings);
}
