using Factory.Core.Configuration;
using Factory.Tests.Support;

namespace Factory.Tests.Configuration;

/// <summary>REQ-nj7d AC1: <c>reviewFixRunType</c> names the run type the review board's fix starts.</summary>
public sealed class ReviewFixRunTypeTests : IDisposable
{
  private readonly FactoryConfigCopy _copy = new();

  public void Dispose() => _copy.Dispose();

  [Fact]
  public async Task LoadAsync_WhenTheRepositoryConfigurationIsRead_ShouldNameFixReview() =>
    Assert.Equal("fix-review", (await _copy.LoadAsync()).RequireValid().ReviewFixRunType);

  [Fact]
  public async Task LoadAsync_WhenTheKeyIsMissing_ShouldOfferNoFix()
  {
    _copy.Replace("run-types.yaml", "reviewFixRunType: fix-review\n", "");

    Assert.Null((await _copy.LoadAsync()).RequireValid().ReviewFixRunType);
  }

  [Fact]
  public async Task LoadAsync_WhenTheKeyNamesAnUnknownRunType_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "reviewFixRunType: fix-review", "reviewFixRunType: repair");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.StartsWith("reviewFixRunType 'repair' is not one of", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenTheKeyNamesAReportRunType_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "reviewFixRunType: fix-review", "reviewFixRunType: triage");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("reviewFixRunType 'triage' must have autonomy pull-request: a review fix adds a commit to a pull request", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenTheKeyNamesARunTypeWithIssueTypes_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "reviewFixRunType: fix-review", "reviewFixRunType: add-tests");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("reviewFixRunType 'add-tests' must not list issueTypes: only the review board starts it", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenTheKeyNamesTheDefaultRunType_ShouldReportIt()
  {
    _copy.Replace("run-types.yaml", "defaultRunType: implement-ticket", "defaultRunType: fix-review");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal("reviewFixRunType 'fix-review' cannot be the defaultRunType: only the review board starts it", problem.Message);
  }

  [Fact]
  public async Task Planned_WhenLoaded_ShouldLeaveOutTheReviewFixRunType()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.DoesNotContain(RunTypeChooser.Planned(config), t => t.Name == "fix-review");
  }
}
