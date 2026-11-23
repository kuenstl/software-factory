using Factory.Executors.Verification;

namespace Factory.Tests.Verification;

public class GherkinParsingTests
{
  [Fact]
  public void ParseGherkin_WhenThereIsAnOutline_ShouldMakeOneScenarioPerRow()
  {
    const string feature = """
      Feature: Targets
        Scenario: Plain
          Given a target of 20 °C
        Scenario Outline: Out of range <t>
          Given a target of 20 °C
          When the user sets <t> °C
          Then the change is rejected
          Examples:
            | t  |
            | 4  |
            | 31 |
      """;

    var scenarios = StepBindingScenarioRunner.ParseGherkin(feature);

    Assert.Equal(["Plain", "Out of range 4 (4)", "Out of range 31 (31)"], scenarios.Select(s => s.Title));
    Assert.Equal(["a target of 20 °C"], scenarios[0].Steps);
    Assert.Equal("the user sets 31 °C", scenarios[2].Steps[1]);
  }

  [Fact]
  public void ParseGherkin_WhenThereIsABackground_ShouldPutItsStepsFirstInEveryScenario()
  {
    const string feature = """
      Feature: F
        Background:
          Given a target of 20 °C
        Example: Night
          When it is 23:00
        Rule: Day
          Background:
            And it is 12:00
          Scenario: Noon
            Then the effective target is 20 °C
      """;

    var scenarios = StepBindingScenarioRunner.ParseGherkin(feature);

    Assert.Equal(["a target of 20 °C", "it is 23:00"], scenarios[0].Steps);
    Assert.Equal(["a target of 20 °C", "it is 12:00", "the effective target is 20 °C"], scenarios[1].Steps);
  }

  [Fact]
  public void ParseGherkin_WhenAnOutlineHasTwoTablesWithDifferentHeaders_ShouldFillEachRowFromItsOwnHeader()
  {
    const string feature = """
      Feature: F
        Scenario Outline: S
          When the user sets <a> °C
          Examples:
            | a |
            | 4 |
          Examples:
            | b | a  |
            | x | 31 |
      """;

    Assert.Equal(["the user sets 4 °C", "the user sets 31 °C"], StepBindingScenarioRunner.ParseGherkin(feature).Select(s => s.Steps[0]));
  }
}
