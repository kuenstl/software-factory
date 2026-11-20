using Factory.Core.Refinement;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC8, AC9: examples to Gherkin (ported from agent-pipeline's gherkin.ts).</summary>
public class GherkinTests
{
  [Fact]
  public void ParseExample_WhenGivenWhenThen_ShouldReturnThreeSteps()
  {
    var steps = GherkinExamples.ParseExample("Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C.");

    Assert.Equal([("Given", "a target of 20 °C"), ("When", "it is 23:00"), ("Then", "the effective target is 17 °C")], steps!.Select(s => (s.Keyword, s.Text)));
  }

  [Fact]
  public void ParseExample_WhenThereAreAndClauses_ShouldAddAndSteps()
  {
    var steps = GherkinExamples.ParseExample("Given a target, and night mode, when it is 23:00, then it heats less but stays above 5 °C");

    Assert.Equal(["Given", "And", "When", "Then", "And"], steps!.Select(s => s.Keyword));
  }

  [Theory]
  [InlineData("it should reject 40 degrees")]
  [InlineData("When it is 23:00, then it is 17 °C")]
  [InlineData("Given a target, then it is 17 °C")]
  [InlineData("Given a target, when it is 23:00")]
  [InlineData("Given a target, when , then x")]
  [InlineData("Before: given a target, when x, then y")]
  public void ParseExample_WhenTheFormIsWrong_ShouldReturnNull(string sentence) => Assert.Null(GherkinExamples.ParseExample(sentence));

  [Theory]
  [InlineData("The target is lowered at night", "the-target-is-lowered-at-night")]
  [InlineData("Größe über 30 °C", "grosse-uber-30-c")]
  [InlineData("!!!", "")]
  public void Slugify_WhenGivenText_ShouldGiveAPlainSlug(string text, string slug) => Assert.Equal(slug, GherkinExamples.Slugify(text));

  [Fact]
  public void Slugify_WhenTooLong_ShouldCutAtAWordBoundary()
  {
    Assert.Equal("one-two", GherkinExamples.Slugify("one two three", 8));
  }

  [Fact]
  public void FeatureFileNames_WhenRulesRepeat_ShouldStayUnique()
  {
    Assert.Equal(["acme-1-night.feature", "acme-1-night-2.feature", "acme-1-rule-3.feature"], GherkinExamples.FeatureFileNames("ACME-1", ["Night", "Night", "!!"]));
  }

  [Fact]
  public void Feature_WhenBuilt_ShouldHaveOneScenarioPerExampleTitledByItsGiven()
  {
    var feature = GherkinExamples.Feature("ACME-101", "Night mode", "Residents save energy.", "Lowered at night",
      ["Given a target of 20 °C, when it is 23:00, then it is 17 °C", "Given a target of 20 °C, when it is 05:59, then it is 17 °C"]);

    Assert.StartsWith("@ACME-101\nFeature: Night mode — Lowered at night\n\n  Residents save energy.\n\n  Scenario: A target of 20 °C\n    Given a target of 20 °C\n    When it is 23:00\n", feature);
    Assert.Contains("  Scenario: A target of 20 °C (2)\n", feature);
  }
}
