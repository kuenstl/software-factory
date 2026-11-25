using Factory.Executors.Copilot;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC8, REQ-013 AC4: reading the test command's result.</summary>
public class TestCommandTests
{
  private const string Passing = "Passed!  - Failed:     0, Passed:     9, Skipped:     0, Total:     9";

  [Fact]
  public void Read_WhenTheCommandSucceeds_ShouldCountTheSummary() =>
    Assert.Equal((9, 0), Counts(TestCommand.Read("dotnet test", Passing, 0)));

  [Fact]
  public void Read_WhenOneProjectPassesAndAnotherDoesNotBuild_ShouldCountAFailure()
  {
    var result = TestCommand.Read("dotnet test", Passing + "\nerror CS1002: ; expected [Other.Tests.csproj]\n", 1);

    Assert.Equal((9, 1), Counts(result));
  }

  [Fact]
  public void Read_WhenTheCommandFailsWithoutASummary_ShouldCountOneFailure() =>
    Assert.Equal((0, 1), Counts(TestCommand.Read("dotnet test", "Build FAILED.", 1)));

  [Fact]
  public void Read_WhenTheSummaryCountsFailures_ShouldKeepThem() =>
    Assert.Equal((7, 2), Counts(TestCommand.Read("dotnet test", "Failed!  - Failed:     2, Passed:     7, Skipped:     0, Total:     9", 1)));

  [Fact]
  public void Read_WhenACountIsTooLargeForAnInt_ShouldNotThrow() =>
    Assert.Equal(int.MaxValue, TestCommand.Read("dotnet test", "Failed: 99999999999999, Passed: 1, Skipped: 0", 1).Failed);

  private static (int Passed, int Failed) Counts(Factory.Core.Execution.TestResults results) => (results.Passed, results.Failed);
}
