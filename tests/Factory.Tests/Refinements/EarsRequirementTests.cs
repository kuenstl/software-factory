using Factory.Core.Refinement;

namespace Factory.Tests.Refinements;

/// <summary>REQ-038 AC1, AC2: the EARS patterns of a rule.</summary>
public class EarsRequirementTests
{
  [Theory]
  [InlineData("The system shall save every change.", EarsPattern.Ubiquitous)]
  [InlineData("When the user removes the last item, the system shall delete the order.", EarsPattern.EventDriven)]
  [InlineData("While offline, the system shall queue all orders.", EarsPattern.StateDriven)]
  [InlineData("If the payment fails, then the system shall keep the cart.", EarsPattern.Unwanted)]
  [InlineData("Where gift wrap is enabled, the system shall show the option.", EarsPattern.Optional)]
  [InlineData("While offline, when the user places an order, the system shall queue it.", EarsPattern.Complex)]
  [InlineData("  when THE timer ends the thermostat SHALL beep", EarsPattern.EventDriven)]
  public void Parse_WhenTheSentenceFitsAPattern_ShouldNameIt(string sentence, EarsPattern pattern)
  {
    var rule = EarsRequirement.Parse(sentence);

    Assert.Equal((pattern, sentence.Trim()), (rule?.Pattern, rule?.Sentence));
  }

  [Theory]
  [InlineData("")]
  [InlineData("The system saves every change.")]
  [InlineData("The system shall")]
  [InlineData("Shall save every change.")]
  [InlineData("If the payment fails, the system shall keep the cart.")]
  [InlineData("When, the system shall beep.")]
  [InlineData("The marshall approves.")]
  public void Parse_WhenTheSentenceIsNotEars_ShouldReturnNull(string sentence)
  {
    Assert.Null(EarsRequirement.Parse(sentence));
  }

  [Fact]
  public void ParseRuleLine_WhenNameAndSentenceAreGiven_ShouldSplitAtTheFirstColon()
  {
    var line = EarsRequirement.ParseRuleLine("Night setback: When it is 22:00, the thermostat shall lower the target");

    Assert.Equal(("Night setback", EarsPattern.EventDriven, "When it is 22:00, the thermostat shall lower the target"), (line?.Name, line?.Rule.Pattern, line?.Rule.Sentence));
  }

  [Theory]
  [InlineData("Night setback")]
  [InlineData(": The thermostat shall lower the target")]
  [InlineData("The thermostat shall lower the target")]
  [InlineData("Night setback: lower the target")]
  public void ParseRuleLine_WhenNameOrSentenceIsMissing_ShouldReturnNull(string line)
  {
    Assert.Null(EarsRequirement.ParseRuleLine(line));
  }

  [Theory]
  [InlineData(EarsPattern.Ubiquitous, "ubiquitous")]
  [InlineData(EarsPattern.EventDriven, "event-driven")]
  [InlineData(EarsPattern.StateDriven, "state-driven")]
  [InlineData(EarsPattern.Unwanted, "unwanted behaviour")]
  [InlineData(EarsPattern.Optional, "optional feature")]
  [InlineData(EarsPattern.Complex, "complex")]
  public void Label_WhenAPatternIsGiven_ShouldNameItAsPeopleSayIt(EarsPattern pattern, string label)
  {
    Assert.Equal(label, EarsRequirement.Label(pattern));
  }
}
