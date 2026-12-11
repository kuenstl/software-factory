using Factory.Core.Ports;

namespace Factory.Tests.Connectors.Contracts;

/// <summary>
/// REQ-015: what every <see cref="IIssueTracker"/> must do, written once and
/// run against each implementation. Implementations under test hold the demo
/// project <c>ACME</c> with ACME-101…ACME-108 (DemoData), or the same tickets as GitHub issues (<see cref="Project"/>). A subclass for a real
/// Jira needs such a project in a test instance; never point it at a
/// production Jira, the write tests create comments and sub-tasks.
/// </summary>
public abstract class IssueTrackerContract
{
  protected abstract IIssueTracker CreateTracker();

  /// <summary>The demo project: <c>ACME</c> in Jira, the key prefix <c>thermostat</c> for GitHub issues (REQ-039).</summary>
  protected virtual string Project => "ACME";

  private string Key(int number) => $"{Project}-{number}";

  [Fact]
  public async Task ListIssuesAsync_WhenProjectHasIssues_ShouldReturnThemInKeyOrder()
  {
    var issues = await CreateTracker().ListIssuesAsync(Project);

    Assert.Equal(Enumerable.Range(101, 8).Select(Key), issues.Select(i => i.Key));
  }

  [Fact]
  public async Task ListIssuesAsync_WhenIssuesHaveComments_ShouldLeaveCommentsOut()
  {
    var tracker = CreateTracker();
    await tracker.AddCommentAsync(Key(101), "hello");

    var issues = await tracker.ListIssuesAsync(Project);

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
    Assert.Null(await CreateTracker().GetIssueAsync(Key(999)));
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueExists_ShouldShowTheCommentOnTheIssue()
  {
    var tracker = CreateTracker();

    var comment = await tracker.AddCommentAsync(Key(101), "Spec approved");

    var issue = await tracker.GetIssueAsync(Key(101));
    Assert.Contains(issue!.Comments, c => c.Id == comment.Id && c.Body == "Spec approved");
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueDoesNotExist_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateTracker().AddCommentAsync(Key(999), "x"));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenParentExists_ShouldCreateASubTaskUnderTheParent()
  {
    var tracker = CreateTracker();

    var subTask = await tracker.CreateSubTaskAsync(Key(101), "Add setback constant", "");

    var read = await tracker.GetIssueAsync(subTask.Key);
    Assert.Equal((Key(101), "Add setback constant"), (read!.ParentKey, read.Summary));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenProjectExists_ShouldCreateAnIssueWithoutAParentInTheProject()
  {
    var tracker = CreateTracker();

    var created = await tracker.CreateIssueAsync(Project, "Frost protection", "Keep pipes from freezing.");

    var read = await tracker.GetIssueAsync(created.Key);
    Assert.Equal(("Frost protection", null), (read!.Summary, read.ParentKey));
    Assert.StartsWith(Project + "-", created.Key);
    Assert.Contains(await tracker.ListIssuesAsync(Project), i => i.Key == created.Key);
  }
}
