using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-qj87 AC17: steps without a step definition, read from the attributes' expressions as Reqnroll matches them.</summary>
public sealed class StepDefinitionScanTests
{
  private static bool Bound(string code, string step) => StepDefinitionScan.IsBound(StepDefinitionScan.Parse([code]), step);

  [Theory]
  [InlineData("a target of 20 °C", true)]
  [InlineData("a thermostat with a target of 20.5 °C", true)]
  [InlineData("a thermostat with a set target of 20 °C", false)]
  [InlineData("the time is 23:00", true)]
  [InlineData("it is Monday 07:00", true)]
  [InlineData("Boost is pressed", false)]
  public void Read_WhenGivenTheDemoRepositorysSteps_ShouldMatchAsReqnrollDoes(string step, bool bound)
  {
    var steps = RepositoryRoot.Combine("samples", "demo-repo", "tests", "Acme.Thermostat.Tests");

    Assert.Equal(bound, StepDefinitionScan.IsBound(StepDefinitionScan.Read(steps), step));
  }

  [Theory]
  [InlineData("""[Given("^Boost is pressed$")]""", "Boost is pressed", true)]
  [InlineData("""[Given("Boost is pressed")]""", "Boost is pressed now", false)]
  [InlineData("""[Then("^the target is (\\d+) °C$")]""", "the target is 21 °C", true)]
  [InlineData("""[When(@"^the user sets ""(.*)""$")]""", "the user sets \"21\"", true)]
  [InlineData("""[Reqnroll.StepDefinition("^boost is pressed$")]""", "Boost is pressed", false)]
  [InlineData("""[Binding, StepDefinitionAttribute("^Boost is pressed$")]""", "Boost is pressed", true)]
  [InlineData("[Given(\"\"\"^Boost is pressed$\"\"\")]", "Boost is pressed", true)]
  public void Parse_WhenGivenARegularExpression_ShouldAnchorItAndMatchCaseSensitively(string code, string step, bool bound) =>
    Assert.Equal(bound, Bound(code, step));

  [Theory]
  [InlineData("""[Given("a target of {int} °C")]""", "a target of 20 °C", true)]
  [InlineData("""[Given("a target of {int} °C")]""", "a target of twenty °C", false)]
  [InlineData("""[Given("the user types {string}")]""", "the user types \"hi\"", true)]
  [InlineData("""[Given("I have {int} cucumber(s)")]""", "I have 1 cucumber", true)]
  [InlineData("""[Given("I have {int} cucumber(s)")]""", "I have 2 cucumbers", true)]
  [InlineData("""[Given("a target of {float} °C")]""", "a target of 20.5 °C", true)]
  [InlineData("""[Given("Boost is pressed")]""", "Boost is pressed", true)]
  public void Parse_WhenGivenACucumberExpression_ShouldMatchItsParametersAndOptionalText(string code, string step, bool bound) =>
    Assert.Equal(bound, Bound(code, step));

  [Fact]
  public void Parse_WhenTheExpressionUsesAConstant_ShouldFillItIn()
  {
    const string Code = """
      private const string Number = @"(\d+)";
      [StepDefinition($@"^a target of {Number} °C$")]
      public void A() { }
      """;

    Assert.True(Bound(Code, "a target of 20 °C"));
    Assert.False(Bound(Code, "a set target of 20 °C"));
  }

  [Theory]
  [InlineData("[Given]\npublic void Boost_is_pressed() { }")]
  [InlineData("""[Given(Patterns.Boost)]""")]
  [InlineData("""[Given($"^a {Elsewhere.Name}$")]""")]
  [InlineData("""[Given("^Boost " + "is pressed$")]""")]
  [InlineData("""[Given("Boost/Turbo is pressed")]""")]
  public void Parse_WhenTheExpressionCannotBeRead_ShouldMatchEveryStep(string code) =>
    Assert.True(Bound(code, "anything at all"));

  [Fact]
  public void Read_WhenTheProjectBindsStepsFromAnotherAssembly_ShouldMatchEveryStep()
  {
    using var project = new TempDirectory();
    File.WriteAllText(Path.Combine(project.Path, "reqnroll.json"), """{ "bindingAssemblies": [ { "assembly": "SharedStepDefinitions" } ] }""");

    Assert.True(StepDefinitionScan.IsBound(StepDefinitionScan.Read(project.Path), "anything at all"));
  }

  [Fact]
  public void Read_WhenTheFolderIsMissing_ShouldBindNothing() =>
    Assert.False(StepDefinitionScan.IsBound(StepDefinitionScan.Read("/no/such/folder"), "x"));

  [Fact]
  public void IsBound_WhenAPatternBacktracksForever_ShouldTimeOutAndCountAsBound() =>
    Assert.True(Bound("""[Given("^(a+)+$")]""", new string('a', 64) + "b"));

  [Fact]
  public void Parse_WhenThereAreNoStepDefinitions_ShouldBindNothing() =>
    Assert.False(Bound("[Fact]\npublic void Test() { Given(\"x\"); }", "x"));
}
