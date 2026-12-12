using Factory.Core.Ports;

namespace Factory.Tests.Connectors.Contracts;

/// <summary>
/// REQ-015: what every <see cref="IIssueTracker"/> must do, written once and
/// run against each implementation. Implementations under test hold the demo
/// project <c>ACME</c> with ACME-101…ACME-108 (DemoData). A subclass for a real
/// Jira needs such a project in a test instance; never point it at a
/// production Jira, the write tests create comments and sub-tasks.
/// </summary>
public abstract class IssueTrackerContract
{
  protected abstract IIssueTracker CreateTracker();

  [Fact]
  public async Task ListIssuesAsync_WhenProjectHasIssues_ShouldReturnThemInKeyOrder()
  {
    var issues = await CreateTracker().ListIssuesAsync("ACME");

    Assert.Equal(["ACME-101", "ACME-102", "ACME-103", "ACME-104", "ACME-105", "ACME-106", "ACME-107", "ACME-108"], issues.Select(i => i.Key));
  }

  [Fact]
  public async Task ListIssuesAsync_WhenIssuesHaveComments_ShouldLeaveCommentsOut()
  {
    var tracker = CreateTracker();
    await tracker.AddCommentAsync("ACME-101", "hello");

    var issues = await tracker.ListIssuesAsync("ACME");

    Assert.All(issues, i => Assert.Empty(i.Comments));
  }

  [Fact]
  public async Task ListIssuesAsync_WhenProjectIsUnknown_ShouldReturnNothing()
  {
    Assert.Empty(await CreateTracker().ListIssuesAsync("NOPE"));
  }

  [Fact]
  public async Task GetIssueAsync_WhenIssueDoesNotExist_ShouldReturnNull()
  {
    Assert.Null(await CreateTracker().GetIssueAsync("ACME-999"));
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueExists_ShouldShowTheCommentOnTheIssue()
  {
    var tracker = CreateTracker();

    var comment = await tracker.AddCommentAsync("ACME-101", "Spec approved");

    var issue = await tracker.GetIssueAsync("ACME-101");
    Assert.Contains(issue!.Comments, c => c.Id == comment.Id && c.Body == "Spec approved");
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueDoesNotExist_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateTracker().AddCommentAsync("ACME-999", "x"));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenParentExists_ShouldCreateASubTaskUnderTheParent()
  {
    var tracker = CreateTracker();

    var subTask = await tracker.CreateSubTaskAsync("ACME-101", "Add setback constant", "");

    var read = await tracker.GetIssueAsync(subTask.Key);
    Assert.Equal(("ACME-101", "Add setback constant"), (read!.ParentKey, read.Summary));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenProjectExists_ShouldCreateAnIssueWithoutAParentInTheProject()
  {
    var tracker = CreateTracker();

    var created = await tracker.CreateIssueAsync("ACME", new NewIssue("Frost protection", "Keep pipes from freezing."));

    var read = await tracker.GetIssueAsync(created.Key);
    Assert.Equal(("Frost protection", null), (read!.Summary, read.ParentKey));
    Assert.StartsWith("ACME-", created.Key);
    Assert.Contains(await tracker.ListIssuesAsync("ACME"), i => i.Key == created.Key);
  }

  [Fact]
  public async Task CreateIssueAsync_WhenNoTypeIsChosen_ShouldCreateTheDefaultFeatureType()
  {
    var tracker = CreateTracker();

    var created = await tracker.CreateIssueAsync("ACME", new NewIssue("Frost protection", ""));

    Assert.Equal(tracker.FeatureIssueTypes[0], created.IssueType);
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheTypeIsNotAFeatureType_ShouldRefuseIt()
  {
    await Assert.ThrowsAsync<ArgumentException>(() => CreateTracker().CreateIssueAsync("ACME", new NewIssue("x", "") { IssueType = "No such type" }));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenCreated_ShouldBeMarkedAsASubTask()
  {
    var tracker = CreateTracker();

    var subTask = await tracker.CreateSubTaskAsync("ACME-101", "Add setback constant", "");

    Assert.True((await tracker.GetIssueAsync(subTask.Key))!.IsSubTask);
    Assert.DoesNotContain(await tracker.ListIssuesAsync("ACME"), i => i.IsSubTask && i.Key != subTask.Key);
  }

  [Fact]
  public async Task TransitionAsync_WhenTheIssueDoesNotExist_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateTracker().TransitionAsync("ACME-999", "In Progress"));
  }

  [Fact]
  public async Task TransitionAsync_WhenTheIssueExists_ShouldShowTheNewStatus()
  {
    var tracker = CreateTracker();

    await tracker.TransitionAsync("ACME-101", "In Progress");

    Assert.Equal("In Progress", (await tracker.GetIssueAsync("ACME-101"))!.Status);
  }
}
