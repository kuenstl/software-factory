using System.Text;
using Factory.Connectors.Fakes;
using Factory.Core.Ports;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors.Contracts;

/// <summary>The fakes honour the port contracts (REQ-015), plus what only the fakes offer.</summary>
public sealed class InMemoryJiraContractTests : IssueTrackerContract
{
  protected override IIssueTracker CreateTracker() => DemoData.CreateJira(new FixedTimeProvider());

  [Fact]
  public async Task AddCommentAsync_WhenCalled_ShouldWriteAsTheServiceAccountAtTheCurrentTime()
  {
    var comment = await CreateTracker().AddCommentAsync("ACME-101", "x");

    Assert.Equal((FakeIdentity.ServiceAccount, FixedTimeProvider.DefaultNow), (comment.Author, comment.Created));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenCalled_ShouldTakeTheNextKeyOfTheProject()
  {
    var subTask = await CreateTracker().CreateSubTaskAsync("ACME-101", "x", "");

    Assert.Equal("ACME-109", subTask.Key);
  }
}

/// <summary>REQ-039: the demo tickets as GitHub issues honour the same contract.</summary>
public sealed class InMemoryGitHubIssueTrackerContractTests : IssueTrackerContract
{
  protected override IIssueTracker CreateTracker() => DemoData.CreateGitHubIssueTracker(new FixedTimeProvider());

  protected override string Project => DemoData.GitHubIssuePrefix;

  [Fact]
  public async Task CreateIssueAsync_WhenCalled_ShouldOpenAnIssueOfTheDefaultType()
  {
    var created = await CreateTracker().CreateIssueAsync("thermostat", "Frost protection", "");

    Assert.Equal(("thermostat-109", "Issue", "open"), (created.Key, created.IssueType, created.Status));
  }

  [Fact]
  public async Task GetIssueAsync_WhenTheDemoTicketHasCriteria_ShouldKeepThemAndListThemInTheBody()
  {
    var issue = await CreateTracker().GetIssueAsync("thermostat-101");

    Assert.Equal(2, issue!.AcceptanceCriteria.Count);
    Assert.Contains("## Acceptance criteria", issue.Description);
  }
}

public sealed class InMemoryGitHubIssuesTests
{
  [Fact]
  public async Task GetIssueAsync_WhenTheDemoIssueIsAskedForInAnyCase_ShouldReturnIt()
  {
    var issue = await DemoData.CreateGitHubIssues().GetIssueAsync(new RepositoryRef("ACME", "Thermostat-App"), 12);

    Assert.Equal("Show night mode in the app", issue!.Title);
  }

  [Fact]
  public async Task GetIssueAsync_WhenTheNumberIsUnknown_ShouldReturnNull()
  {
    Assert.Null(await DemoData.CreateGitHubIssues().GetIssueAsync(DemoData.AppRepository, 999));
  }
}

public sealed class InMemoryBitbucketContractTests : SourceControlContract
{
  protected override ISourceControl CreateSourceControl() => DemoData.CreateBitbucket(new FixedTimeProvider());

  protected override RepositoryRef Repository => DemoData.Repository;

  protected override string Patch => FakeExecutor.LoadPatch("ACME-101")!;

  [Fact]
  public async Task PushBranchAsync_WhenSamePushHappensInTwoFakes_ShouldProduceTheSameCommit()
  {
    var first = await CreateSourceControl().PushBranchAsync(Repository, "factory/a", "main", Patch, "m");
    var second = await CreateSourceControl().PushBranchAsync(Repository, "factory/a", "main", Patch, "m");

    Assert.Equal(first.LatestCommit, second.LatestCommit);
  }

  [Fact]
  public async Task PushBranchAsync_WhenRepositoryIsUnknown_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateSourceControl().PushBranchAsync(new RepositoryRef("X", "y"), "b", "main", Patch, "m"));
  }

  [Fact]
  public async Task CommentsOf_WhenCommentsWerePosted_ShouldListThemOldestFirst()
  {
    var bitbucket = DemoData.CreateBitbucket(new FixedTimeProvider());
    await bitbucket.PushBranchAsync(Repository, "factory/a", "main", Patch, "m");
    var pr = await bitbucket.CreatePullRequestAsync(Repository, new NewPullRequest("A", "", "factory/a", "main"));
    await bitbucket.AddPullRequestCommentAsync(Repository, pr.Id, "first", null);
    await bitbucket.AddPullRequestCommentAsync(Repository, pr.Id, "second", null);

    Assert.Equal(["first", "second"], bitbucket.CommentsOf(pr.Id).Select(c => c.Text));
  }
}

public sealed class InMemoryTeamCityContractTests : BuildServerContract
{
  protected override IBuildServer CreateBuildServer() => DemoData.CreateTeamCity();

  protected override string BuildType => DemoData.AiBuildType;

  [Fact]
  public async Task Finish_WhenBuildRan_ShouldPublishArtifactsAndTheOutcome()
  {
    var teamCity = DemoData.CreateTeamCity();
    var build = await teamCity.TriggerBuildAsync(BuildType, "main", new Dictionary<string, string>());
    teamCity.Start(build.Id);

    teamCity.Finish(build.Id, succeeded: true, new Dictionary<string, byte[]> { ["patch.diff"] = Encoding.UTF8.GetBytes("diff") });

    var finished = await teamCity.GetBuildAsync(build.Id);
    Assert.Equal((BuildState.Finished, true, "diff"), (finished!.State, finished.Succeeded, Encoding.UTF8.GetString(await teamCity.DownloadArtifactAsync(build.Id, "patch.diff"))));
  }

  [Fact]
  public async Task Start_WhenBuildAlreadyFinished_ShouldThrow()
  {
    var teamCity = DemoData.CreateTeamCity();
    var build = await teamCity.TriggerBuildAsync(BuildType, "main", new Dictionary<string, string>());
    teamCity.Finish(build.Id, succeeded: true, new Dictionary<string, byte[]>());

    Assert.Throws<InvalidOperationException>(() => teamCity.Start(build.Id));
  }
}
