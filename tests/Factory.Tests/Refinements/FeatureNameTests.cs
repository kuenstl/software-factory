using Factory.Core.Domain;
using Factory.Core.Refinement;

namespace Factory.Tests.Refinements;

/// <summary>REQ-037 AC14, ADR-0056: a new feature is named from its idea.</summary>
public sealed class FeatureNameTests
{
  [Theory]
  [InlineData("Frost guard", "Frost guard")]
  [InlineData("  Frost guard ", "Frost guard")]
  [InlineData("", null)]
  [InlineData("   ", null)]
  [InlineData(null, null)]
  [InlineData("Frost\nguard", null)]
  [InlineData("Frost\tguard", null)]
  public void Clean_WhenGivenAName_ShouldTrimItOrRefuseIt(string? name, string? expected) =>
    Assert.Equal(expected, FeatureName.Clean(name));

  [Fact]
  public void Clean_WhenTheNameIsLongerThanJiraTakes_ShouldRefuseIt()
  {
    Assert.Null(FeatureName.Clean(new string('a', FeatureName.MaxLength + 1)));
    Assert.NotNull(FeatureName.Clean(new string('a', FeatureName.MaxLength)));
  }

  [Theory]
  [InlineData("Keep pipes from freezing.", "Keep pipes from freezing")]
  [InlineData("keep pipes from freezing! More later.", "Keep pipes from freezing")]
  [InlineData("Lower the temperature by 1.5 °C at night.", "Lower the temperature by 1.5 °C at night")]
  [InlineData("Keep pipes from freezing while the residents are away on holiday.", "Keep pipes from freezing while the residents")]
  [InlineData("Lock the buttons\nso children cannot change anything", "Lock the buttons")]
  [InlineData("Lock the buttons, the menu,", "Lock the buttons, the menu")]
  [InlineData("Show the temperature of the living room and the", "Show the temperature of the living room")]
  [InlineData("The", "The")]
  [InlineData("", "New feature")]
  [InlineData(" . ", "New feature")]
  public void From_WhenGivenAnIdea_ShouldNameTheFeatureFromItsFirstSentence(string idea, string expected) =>
    Assert.Equal(expected, FeatureName.From(idea));

  [Fact]
  public void From_WhenTheWordsAreLong_ShouldStopAtAWordBoundaryWithinTheLimit()
  {
    var name = FeatureName.From(string.Join(' ', Enumerable.Repeat("thermostatically", 8)));

    Assert.True(name.Length <= FeatureName.MaxDerivedLength);
    Assert.EndsWith("thermostatically", name);
  }

  [Fact]
  public void From_WhenOneWordIsLongerThanTheLimit_ShouldCutIt() =>
    Assert.Equal(FeatureName.MaxDerivedLength, FeatureName.From(new string('a', 200)).Length);

  [Fact]
  public void FeatureLabel_WhenTheFeatureHasNoNameYet_ShouldShowTheStartOfItsFirstMessage()
  {
    var named = new Refinement { NewFeature = true, FeatureSummary = "Frost guard", FeatureDescription = "Keep pipes from freezing." };
    var unnamed = new Refinement { NewFeature = true, FeatureDescription = "Keep pipes\nfrom freezing." };
    var lengthy = new Refinement { NewFeature = true, FeatureDescription = new string('a', 100) };

    Assert.Equal("Frost guard", named.FeatureLabel);
    Assert.Equal("Keep pipes from freezing.", unnamed.FeatureLabel);
    Assert.Equal(new string('a', 80) + "…", lengthy.FeatureLabel);
  }
}
