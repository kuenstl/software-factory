using Factory.Connectors.Fakes;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

public class InMemoryJiraTests
{
  private readonly FixedTimeProvider _time = new();

  [Fact]
  public async Task ListIssuesAsync_WhenProjectIsTheDemoProject_ShouldReturnTheDemoTicketsInKeyOrder()
  {
    var jira = DemoData.CreateJira(_time);

    var issues = await jira.ListIssuesAsync(DemoData.ProjectKey);

    Assert.Equal(["ACME-101", "ACME-102", "ACME-103", "ACME-104"], issues.Select(i => i.Key));
  }

  [Fact]
  public async Task ListIssuesAsync_WhenProjectIsUnknown_ShouldReturnNothing()
  {
    var jira = DemoData.CreateJira(_time);

    Assert.Empty(await jira.ListIssuesAsync("NOPE"));
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueExists_ShouldAppendTheCommentAsTheServiceAccount()
  {
    var jira = DemoData.CreateJira(_time);

    await jira.AddCommentAsync("ACME-101", "Spec approved");

    var comment = Assert.Single((await jira.GetIssueAsync("ACME-101"))!.Comments);
    Assert.Equal(("Spec approved", FakeIdentity.ServiceAccount, FixedTimeProvider.DefaultNow), (comment.Body, comment.Author, comment.Created));
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueDoesNotExist_ShouldThrow()
  {
    var jira = DemoData.CreateJira(_time);

    await Assert.ThrowsAsync<KeyNotFoundException>(() => jira.AddCommentAsync("ACME-999", "x"));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenParentExists_ShouldCreateTheNextKeyUnderTheParent()
  {
    var jira = DemoData.CreateJira(_time);

    var subTask = await jira.CreateSubTaskAsync("ACME-101", "Add setback constant", "");

    Assert.Equal(("ACME-105", "ACME-101", "Sub-task"), (subTask.Key, subTask.ParentKey, subTask.IssueType));
  }
}
