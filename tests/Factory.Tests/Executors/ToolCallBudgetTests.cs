using Factory.Executors.Copilot;

namespace Factory.Tests.Executors;

/// <summary>REQ-9p94 AC1, AC2: the tool-call budget and the stall stop.</summary>
public sealed class ToolCallBudgetTests
{
  private static ToolRequest Shell(string command) => new(ToolKind.Shell, "shell", command);

  private static readonly ToolRequest Write = new(ToolKind.Write, "write", Path: "src/A.cs");

  private static readonly ToolRequest Read = new(ToolKind.Read, "read", Path: "src/A.cs");

  [Fact]
  public void Count_WhenWithinTheToolCallBudget_ShouldNotStop()
  {
    var budget = new ToolCallBudget(3, null);

    Assert.All(new[] { Read, Read, Read }, r => Assert.Null(budget.Count(r, allowed: true)));
  }

  [Fact]
  public void Count_WhenOneCallMoreThanTheBudget_ShouldSayWhy()
  {
    var budget = new ToolCallBudget(2, null);
    budget.Count(Read, true);
    budget.Count(Read, true);

    Assert.Equal("the agent asked for more than 2 tool calls (maxToolCalls)", budget.Count(Read, true));
  }

  [Fact]
  public void Count_WhenTheSameCommandRepeatsWithoutAWrite_ShouldStopAtTheLimit()
  {
    var budget = new ToolCallBudget(null, 3);

    Assert.Null(budget.Count(Shell("dotnet test"), true));
    Assert.Null(budget.Count(Read, true));
    Assert.Null(budget.Count(Shell("dotnet  test"), true));
    Assert.Equal("the agent asked for `dotnet test` 3 times without changing a file (repeatsWithoutChange)", budget.Count(Shell("dotnet test "), true));
  }

  [Fact]
  public void Count_WhenAnAllowedWriteComesBetween_ShouldStartCountingAgain()
  {
    var budget = new ToolCallBudget(null, 2);
    budget.Count(Shell("dotnet test"), true);
    budget.Count(Write, allowed: true);

    Assert.Null(budget.Count(Shell("dotnet test"), true));
  }

  [Fact]
  public void Count_WhenTheWriteWasDenied_ShouldNotCountAsAChange()
  {
    var budget = new ToolCallBudget(null, 2);
    budget.Count(Shell("dotnet test"), true);
    budget.Count(Write, allowed: false);

    Assert.NotNull(budget.Count(Shell("dotnet test"), true));
  }

  [Fact]
  public void Count_WhenDifferentCommandsAlternate_ShouldCountEachOnItsOwn()
  {
    var budget = new ToolCallBudget(null, 2);

    Assert.Null(budget.Count(Shell("dotnet build"), true));
    Assert.Null(budget.Count(Shell("dotnet test"), true));
    Assert.NotNull(budget.Count(Shell("dotnet build"), true));
  }

  [Fact]
  public void Count_WhenNoLimitIsSet_ShouldNeverStop()
  {
    var budget = new ToolCallBudget(null, null);

    Assert.All(Enumerable.Range(0, 100), _ => Assert.Null(budget.Count(Shell("dotnet test"), true)));
  }
}
