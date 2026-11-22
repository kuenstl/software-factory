using Factory.Core.Review;

namespace Factory.Tests.Review;

public class CodeContextTests
{
  private static readonly string[] File =
  [
    "namespace Acme;",                                     // 1
    "public sealed class Thermostat",                      // 2
    "{",                                                   // 3
    "    public const double Hysteresis = 0.5;",           // 4
    "",                                                    // 5
    "    public double EffectiveTarget(TimeOnly time) =>", // 6
    "        IsNight(time) ? 17 : 20;",                    // 7
    "",                                                    // 8
    "    public HeatingDemand Demand(double current)",     // 9
    "    {",                                               // 10
    "        var text = \"}\";",                           // 11
    "        return current < 20 ? On : Off;",             // 12
    "    }",                                               // 13
    "}",                                                   // 14
  ];

  [Fact]
  public void Find_WhenTheHunkIsInsideABlockMethod_ShouldReturnTheWholeMethod()
  {
    var context = CodeContext.Find(File, 12, 12);

    Assert.Equal(("Demand", 9, 13), (context.Name, context.FromLine, context.ToLine));
  }

  [Fact]
  public void Find_WhenTheHunkChangesAnExpressionBodiedMember_ShouldReturnIt() =>
    Assert.Equal(("EffectiveTarget", 6, 7), (CodeContext.Find(File, 7, 7).Name, CodeContext.Find(File, 7, 7).FromLine, CodeContext.Find(File, 7, 7).ToLine));

  [Fact]
  public void Find_WhenTheHunkIsBetweenMembers_ShouldFallBackToTheLinesAround()
  {
    var context = CodeContext.Find(File, 4, 4);

    Assert.Null(context.Name);
    Assert.Equal((1, 9), (context.FromLine, context.ToLine));
    Assert.Contains("   4:     public const double Hysteresis = 0.5;", context.Text);
  }
}
