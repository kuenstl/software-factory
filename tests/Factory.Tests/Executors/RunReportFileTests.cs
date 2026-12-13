using Factory.Executors.Copilot;

namespace Factory.Tests.Executors;

/// <summary>REQ-4gb8 AC1: the run report's <c>## Changes</c> section gives the agent's reason per file.</summary>
public sealed class RunReportFileTests
{
  [Fact]
  public void Parse_WhenTheReportHasAChangesSection_ShouldReadOneNotePerBullet()
  {
    var report = RunReportFile.Parse("""
      ## Summary
      Done.

      ## Open questions
      - None

      ## Steps taken
      - Read the spec

      ## Changes
      - `src/Thermostat.cs`: Night mode lowers the target.
      - tests/ThermostatTests.cs: Tests for the night window.
      """);

    Assert.Equal(
      [("src/Thermostat.cs", "Night mode lowers the target."), ("tests/ThermostatTests.cs", "Tests for the night window.")],
      report.ChangeNotes.Select(n => (n.Path, n.Why)));
  }

  [Fact]
  public void Parse_WhenTheReportHasNoChangesSection_ShouldGiveNoNotes()
  {
    Assert.Empty(RunReportFile.Parse("## Summary\nDone.\n").ChangeNotes);
  }

  [Theory]
  [InlineData("`src/A.cs` - why", "src/A.cs", "why")]
  [InlineData("`src/A.cs` — why", "src/A.cs", "why")]
  [InlineData("src/A b.cs: why: and more", "src/A b.cs", "why: and more")]
  public void ChangeOf_WhenABulletNamesAPathAndAReason_ShouldSplitThem(string bullet, string path, string why)
  {
    var note = RunReportFile.ChangeOf(bullet);

    Assert.Equal((path, why), (note!.Path, note.Why));
  }

  [Theory]
  [InlineData("`src/A.cs`")]
  [InlineData("`src/A.cs`: ")]
  [InlineData("`unclosed: why")]
  [InlineData("no reason here")]
  [InlineData(": only a reason")]
  public void ChangeOf_WhenABulletLacksAPathOrAReason_ShouldGiveNull(string bullet) =>
    Assert.Null(RunReportFile.ChangeOf(bullet));

  [Fact]
  public void Protocol_WhenAppendedToAPrompt_ShouldAskForTheChangesSection() =>
    Assert.Contains("`## Changes` (one bullet per file you changed", RunReportFile.Protocol);

  [Fact]
  public void Protocol_WhenAppendedToAPrompt_ShouldSayThatUnallowedOrChainedShellCommandsAreRefused() =>
    Assert.Contains("a shell command the run type does not allow, or one that chains, pipes or redirects commands, is refused", RunReportFile.Protocol);
}
