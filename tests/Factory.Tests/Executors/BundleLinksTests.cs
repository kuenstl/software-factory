using Factory.Core.Execution;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC2: one-time, short-lived bundle links.</summary>
public class BundleLinksTests
{
  private readonly FixedTimeProvider _time = new();

  [Fact]
  public void Redeem_WhenUsedTwice_ShouldOnlyWorkTheFirstTime()
  {
    var links = new BundleLinks(_time);
    var link = links.Issue(7, [1, 2, 3], TimeSpan.FromMinutes(15));

    var first = links.Redeem(link.Token);
    var second = links.Redeem(link.Token);

    Assert.Equal(7, first!.RunId);
    Assert.Equal([1, 2, 3], first.Zip);
    Assert.Null(second);
  }

  [Fact]
  public void Redeem_WhenTheLinkExpired_ShouldRefuse()
  {
    var links = new BundleLinks(_time);
    var link = links.Issue(7, [1], TimeSpan.FromMinutes(15));

    _time.Advance(TimeSpan.FromMinutes(15));

    Assert.Null(links.Redeem(link.Token));
  }

  [Fact]
  public void Issue_WhenCalledTwice_ShouldGiveLongDifferentUrlSafeTokens()
  {
    var links = new BundleLinks(_time);

    var (a, b) = (links.Issue(1, [], TimeSpan.FromMinutes(1)).Token, links.Issue(1, [], TimeSpan.FromMinutes(1)).Token);

    Assert.NotEqual(a, b);
    Assert.Equal(43, a.Length);
    Assert.Matches("^[A-Za-z0-9_-]+$", a);
  }

  [Fact]
  public void Redeem_WhenTheTokenIsUnknown_ShouldRefuse() => Assert.Null(new BundleLinks(_time).Redeem("guess"));
}
