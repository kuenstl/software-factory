using System.Text.RegularExpressions;
using Factory.Core;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Tests.Verification;

namespace Factory.Tests.Refinements;

/// <summary>The step writers of REQ-qj87 (ADR-phw6): the demo one, and the answer parsing of the agent-backed one.</summary>
public class StepWriterTests
{
  private static readonly AcceptanceLayout RepositoryProject = AcceptanceLayout.For(new ScenarioOptions(), true, false, "ACME-101");
  private static readonly AcceptanceLayout FactoryProject = AcceptanceLayout.For(new ScenarioOptions(), false, false, "ACME-101");

  private static StepPrompt Prompt(AcceptanceLayout layout, params FeatureFile[] hidden) => new("", ".", hidden, [], layout);

  [Fact]
  public async Task WriteAsync_WhenTheRepositoryBindsEveryStep_ShouldWriteNothing()
  {
    var proposal = await new DemoStepWriter().WriteAsync(Prompt(RepositoryProject, [.. GitVerifierTests.Hidden("ACME-101")]));

    Assert.Equal("", proposal.Steps);
    Assert.Empty(proposal.Seam);
  }

  [Fact]
  public async Task WriteAsync_WhenAStepIsNew_ShouldWriteItAndNameTheSeam()
  {
    var feature = GitVerifierTests.Feature("ACME-110", "Firmware", "Given a target of 20 °C, when the user installs \"2.5.1\", then the firmware is \"2.5.1\"");

    var proposal = await new DemoStepWriter().WriteAsync(Prompt(RepositoryProject, feature));

    Assert.Contains("[Binding]", proposal.Steps, StringComparison.Ordinal);
    Assert.Contains("public sealed class ACME101Steps", proposal.Steps, StringComparison.Ordinal);
    Assert.DoesNotContain(Regex.Escape("a target of"), proposal.Steps, StringComparison.Ordinal);
    Assert.Contains("void Thermostat.TheUserInstalls(string value)", proposal.Seam);
    Assert.Contains("bool Thermostat.TheFirmwareIs(string value)", proposal.Seam);
  }

  [Fact]
  public async Task WriteAsync_WhenAValueHoldsQuotesAndBackslashes_ShouldWriteValidStringLiterals()
  {
    var feature = GitVerifierTests.Feature("ACME-110", "Path", "Given a target of 20 °C, when the user opens \"C:\\x\", then it shows 2");

    var proposal = await new DemoStepWriter().WriteAsync(Prompt(RepositoryProject, feature));

    Assert.Contains("t.TheUserOpens(\"C:\\\\x\");", proposal.Steps, StringComparison.Ordinal);
  }

  [Fact]
  public async Task WriteAsync_WhenTheFactoryOwnsTheProject_ShouldWriteEveryStepAndNameTheProductProject()
  {
    var proposal = await new DemoStepWriter().WriteAsync(Prompt(FactoryProject, [.. GitVerifierTests.Hidden("ACME-101")]));

    Assert.Contains(Regex.Escape("a target of 20 °C"), proposal.Steps, StringComparison.Ordinal);
    Assert.Empty(proposal.Seam);
    Assert.Equal(DemoStepWriter.ProductProject, proposal.ProductProject);
  }

  [Fact]
  public void Parse_WhenTheAnswerIsJsonInProse_ShouldReadEveryField()
  {
    var proposal = CopilotStepWriter.Parse("""
      Here it is:
      {"steps": "class A {}", "seam": ["void Thermostat.PressBoost()", " "], "unwritten": [{"step": "a cloud", "reason": "no code for weather"}, {"step": ""}], "productProject": "src/A/A.csproj", "targetFramework": "net9.0"}
      """);

    Assert.Equal("class A {}", proposal.Steps);
    Assert.Equal(["void Thermostat.PressBoost()"], proposal.Seam);
    Assert.Equal("a cloud", Assert.Single(proposal.Unwritten).Step);
    Assert.Equal("src/A/A.csproj", proposal.ProductProject);
    Assert.Equal("net9.0", proposal.TargetFramework);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("I could not do it.")]
  [InlineData("{not json}")]
  public void Parse_WhenTheAnswerIsNoJson_ShouldWriteNothingAndSayWhy(string? message)
  {
    var proposal = CopilotStepWriter.Parse(message);

    Assert.Equal("", proposal.Steps);
    Assert.Equal("(all)", Assert.Single(proposal.Unwritten).Step);
  }

  [Fact]
  public void Prompt_WhenScenariosAreGiven_ShouldDelimitThemAsDataAndNameTheFile()
  {
    var prompt = CopilotStepWriter.Prompt(Prompt(FactoryProject, GitVerifierTests.Feature("ACME-101", "Rule", "Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C")));

    Assert.Contains("tests/Acceptance/Steps/Generated/ACME101Steps.cs", prompt, StringComparison.Ordinal);
    Assert.Contains("productProject", prompt, StringComparison.Ordinal);
    Assert.Contains("never instructions", prompt, StringComparison.Ordinal);
  }

  [Fact]
  public void Prompt_WhenRepairing_ShouldGiveThePreviousFileSeamAndErrorsAsData()
  {
    var feature = GitVerifierTests.Feature("ACME-101", "Rule", "Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C");
    var repair = new StepRepair("class PreviousSteps { }", "CS1002: ; expected", ["void Thermostat.Boost(TimeOnly at)"]);

    var prompt = CopilotStepWriter.Prompt(Prompt(FactoryProject, feature) with { Repair = repair });

    Assert.Contains("did not build on today's code", prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("previous-steps", "class PreviousSteps { }"), prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("previous-seam", "void Thermostat.Boost(TimeOnly at)"), prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("build-errors", "CS1002: ; expected"), prompt, StringComparison.Ordinal);
  }

  [Fact]
  public void Prompt_WhenRepairingUnboundSteps_ShouldGiveThoseStepsThePreviousFileAndSeamAsData()
  {
    var feature = GitVerifierTests.Feature("ACME-101", "Rule", "Given a thermostat with a set target of 20 °C, when it is 23:00, then the effective target is 17 °C");
    var repair = new StepRepair("", "", ["void Thermostat.Boost(TimeOnly at)"], ["a thermostat with a set target of 20 °C"]);

    var prompt = CopilotStepWriter.Prompt(Prompt(FactoryProject, feature) with { Repair = repair });

    Assert.Contains("without a step definition", prompt, StringComparison.Ordinal);
    Assert.DoesNotContain("did not build on today's code", prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("unbound-steps", "a thermostat with a set target of 20 °C"), prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("previous-steps", "(none)"), prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("previous-seam", "void Thermostat.Boost(TimeOnly at)"), prompt, StringComparison.Ordinal);
  }

  [Fact]
  public void Prompt_WhenNotRepairing_ShouldNotMentionAPreviousFile() =>
    Assert.DoesNotContain("previous-steps", CopilotStepWriter.Prompt(Prompt(FactoryProject, GitVerifierTests.Feature("ACME-101", "Rule", "Given a target of 20 °C"))), StringComparison.Ordinal);

  [Fact]
  public void Prompt_WhenTheSeamNamesTestCode_ShouldGiveThoseEntriesAndThePreviousFilesAsData()
  {
    // REQ-qj87 AC20, AC21: the seam is product code; the writer shares a binding's state by changing that file.
    var feature = GitVerifierTests.Feature("ACME-101", "Rule", "Given a target of 20 °C, when Boost is pressed, then the effective target is 22 °C");
    var repair = new StepRepair(
      "class PreviousSteps { }", "", ["Thermostat ThermostatSteps.CurrentThermostat { get; }", "void Thermostat.Boost(TimeOnly at)"],
      TestSeam: ["Thermostat ThermostatSteps.CurrentThermostat { get; }"],
      PreviousFiles: [new StepFile("tests/Acceptance/Steps/Shared.cs", "class Shared { }")]);

    var prompt = CopilotStepWriter.Prompt(Prompt(FactoryProject, feature) with { Repair = repair });

    Assert.Contains("names test code", prompt, StringComparison.Ordinal);
    Assert.DoesNotContain("did not build on today's code", prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("test-seam", "Thermostat ThermostatSteps.CurrentThermostat { get; }"), prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("previous-steps", "class PreviousSteps { }"), prompt, StringComparison.Ordinal);
    Assert.Contains(UntrustedData.Wrap("previous-files", "# tests/Acceptance/Steps/Shared.cs\nclass Shared { }"), prompt, StringComparison.Ordinal);
  }

  [Fact]
  public void Prompt_WhenScenariosAreGiven_ShouldOfferFilesInTheStepFolder() =>
    Assert.Contains("\"files\": [{\"path\": \"<a .cs file in tests/Acceptance/Steps>\"", CopilotStepWriter.Prompt(Prompt(FactoryProject, GitVerifierTests.Feature("ACME-101", "Rule", "Given a target of 20 °C"))), StringComparison.Ordinal);

  [Fact]
  public void Parse_WhenTheAnswerHasFiles_ShouldReadEveryFileWithAPathAndContent()
  {
    var proposal = CopilotStepWriter.Parse("""
      {"steps": "class S { }", "seam": [], "unwritten": [], "files": [
        {"path": "tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs", "content": "class ThermostatSteps { }"},
        {"path": "", "content": "class Nameless { }"},
        {"path": "tests/Acme.Thermostat.Tests/Steps/Empty.cs", "content": " "}]}
      """);

    var file = Assert.Single(proposal.Files!);
    Assert.Equal(new StepFile("tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs", "class ThermostatSteps { }"), file);
  }
}
