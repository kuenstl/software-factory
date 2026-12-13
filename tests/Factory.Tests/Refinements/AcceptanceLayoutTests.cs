using Factory.Core;
using Factory.Core.Refinement;

namespace Factory.Tests.Refinements;

/// <summary>REQ-qj87 AC2, AC4 (ADR-phw6): where generated steps go, and the code seam in the spec.</summary>
public class AcceptanceLayoutTests
{
  private static readonly ScenarioOptions Options = new() { Project = "tests/Acme.Thermostat.Tests", Steps = "tests/Acme.Thermostat.Tests/Steps/", FactoryProject = "tests/Acceptance" };

  [Fact]
  public void For_WhenTheProjectReferencesReqnroll_ShouldPutTheStepsInItsStepsFolder() =>
    Assert.Equal(
      new AcceptanceLayout("tests/Acme.Thermostat.Tests", "tests/Acme.Thermostat.Tests/Steps", "tests/Acme.Thermostat.Tests/Steps/Generated/ACME104Steps.cs", "ACME104Steps", false, ""),
      AcceptanceLayout.For(Options, projectHasReqnroll: true, factoryProjectHasReqnroll: false, "ACME-104"));

  [Fact]
  public void For_WhenNoProjectReferencesReqnroll_ShouldGenerateTheFactoryProject() =>
    Assert.Equal(
      new AcceptanceLayout("tests/Acceptance", "tests/Acceptance/Steps", "tests/Acceptance/Steps/Generated/ACME101Steps.cs", "ACME101Steps", true, "tests/Acceptance/Acceptance.csproj") { FactoryOwned = true },
      AcceptanceLayout.For(Options, projectHasReqnroll: false, factoryProjectHasReqnroll: false, "ACME-101"));

  [Fact]
  public void For_WhenAnEarlierPullRequestAddedTheFactoryProject_ShouldUseItWithoutGeneratingIt() =>
    Assert.False(AcceptanceLayout.For(Options, projectHasReqnroll: false, factoryProjectHasReqnroll: true, "ACME-101").GenerateProject);

  [Theory]
  [InlineData("ACME-104", "ACME104Steps")]
  [InlineData("42", "Scenario42Steps")]
  [InlineData("", "ScenarioSteps")]
  public void ClassNameFor_WhenANameHasNoIdentifierShape_ShouldMakeOne(string name, string expected) =>
    Assert.Equal(expected, AcceptanceLayout.ClassNameFor(name));

  [Fact]
  public void Members_WhenSignaturesAreGiven_ShouldNameTheMembers() =>
    Assert.Equal(["Boost", "IsBoosting", "Now"], CodeSeam.Members(["Thermostat.Boost(TimeOnly at)", "bool Thermostat.IsBoosting { get; }", "TimeOnly Clock.Now"]));

  [Fact]
  public void Types_WhenSignaturesAreGiven_ShouldNameTheDeclaringTypesAndConstructors() =>
    Assert.Equal(["Thermostat", "Clock"], CodeSeam.Types(["void Thermostat.Boost(TimeOnly at)", "Thermostat(double target, TimeOnly until)", "TimeOnly Clock.Now", "class BoostState"]));

  [Fact]
  public void WithCodeSeam_WhenASeamIsGiven_ShouldAddItsSectionBeforeOutOfScope()
  {
    var spec = "# Spec\n\n## Rules\n\n- a\n\n## Out of scope\n\n- b\n";

    var withSeam = RefinementDraft.WithCodeSeam(spec, ["Thermostat.Boost(TimeOnly at)"]);

    Assert.Equal("# Spec\n\n## Rules\n\n- a\n\n## Code seam\n\nThe hidden acceptance scenarios call this code; add it with exactly these names and parameters:\n\n- `Thermostat.Boost(TimeOnly at)`\n\n## Out of scope\n\n- b\n", withSeam);
  }

  [Fact]
  public void WithCodeSeam_WhenTheSeamChangesOrGoes_ShouldReplaceOrRemoveTheSection()
  {
    var spec = RefinementDraft.WithCodeSeam("# Spec\n\n## Out of scope\n\n- b\n", ["A.B()"]);

    Assert.Contains("- `C.D()`", RefinementDraft.WithCodeSeam(spec, ["C.D()"]));
    Assert.DoesNotContain("A.B()", RefinementDraft.WithCodeSeam(spec, ["C.D()"]));
    Assert.Equal("# Spec\n\n## Out of scope\n\n- b\n", RefinementDraft.WithCodeSeam(spec, []));
  }

  [Fact]
  public void InTestCode_WhenASignatureAddsToATestType_ShouldNameOnlyThatSignature() =>
    // REQ-qj87 AC20: THERMOSTATDEMO-45's seam asked the agent for a member of the repository's step class.
    Assert.Equal(
      ["Thermostat ThermostatSteps.CurrentThermostat { get; }"],
      CodeSeam.InTestCode(["void Thermostat.Boost(DateTime at)", "Thermostat ThermostatSteps.CurrentThermostat { get; }", "Thermostat(double target, TimeOnly until)"], new HashSet<string> { "ThermostatSteps", "UsageStatisticsSteps" }));

  [Theory]
  [InlineData("tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs", true)]
  [InlineData("tests/Acme.Thermostat.Tests/Steps/Shared/ThermostatContext.cs", true)]
  [InlineData("tests/Acme.Thermostat.Tests/Steps/Generated/ACME104Steps.cs", false)]
  [InlineData("tests/Acme.Thermostat.Tests/Steps/../../../src/Acme.Thermostat/Thermostat.cs", false)]
  [InlineData("tests/Acme.Thermostat.Tests/ThermostatTests.cs", false)]
  [InlineData("src/Acme.Thermostat/Thermostat.cs", false)]
  [InlineData("tests/Acme.Thermostat.Tests/Steps/notes.md", false)]
  public void HoldsStepFile_WhenGivenAPath_ShouldAcceptOnlyOtherCSharpFilesOfTheStepFolder(string path, bool expected) =>
    Assert.Equal(expected, AcceptanceLayout.For(new ScenarioOptions(), true, false, "ACME-104").HoldsStepFile(path));
}
