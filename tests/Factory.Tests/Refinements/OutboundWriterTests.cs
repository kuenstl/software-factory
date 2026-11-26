using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Tests.Support;

namespace Factory.Tests.Refinements;

/// <summary>QUAL-006: every outbound write is audited, failures included.</summary>
public class OutboundWriterTests
{
  private sealed class ListAudit : IAuditLog
  {
    public List<AuditEntry> Entries { get; } = [];

    public Task RecordAsync(string actor, string action, string target, string details, CancellationToken ct = default)
    {
      Entries.Add(new AuditEntry { Actor = actor, Action = action, Target = target, Details = details });
      return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditEntry>> ListAsync(int max, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AuditEntry>>(Entries);
  }

  private readonly ListAudit _audit = new();
  private readonly OutboundWriter _writer;

  public OutboundWriterTests()
  {
    _writer = new OutboundWriter(DemoData.CreateJira(new FixedTimeProvider()), DemoData.CreateBitbucket(new FixedTimeProvider()), DemoData.CreateTeamCity(), _audit);
  }

  [Fact]
  public async Task AddJiraCommentAsync_WhenItWorks_ShouldAuditActorActionAndTarget()
  {
    await _writer.AddJiraCommentAsync("alice", "ACME-101", "hello");

    Assert.Equal(("alice", "jira.comment", "ACME-101"), (_audit.Entries.Single().Actor, _audit.Entries.Single().Action, _audit.Entries.Single().Target));
  }

  [Fact]
  public async Task CreateJiraSubTaskAsync_WhenItWorks_ShouldAuditTheNewKey()
  {
    await _writer.CreateJiraSubTaskAsync("alice", "ACME-101", "Add setback", "");

    Assert.Equal("created ACME-107: Add setback", _audit.Entries.Single().Details);
  }

  [Fact]
  public async Task AddJiraCommentAsync_WhenJiraFails_ShouldAuditTheFailureAndRethrow()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _writer.AddJiraCommentAsync("alice", "ACME-999", "x"));

    Assert.Equal("jira.comment.failed", _audit.Entries.Single().Action);
  }

  [Fact]
  public async Task PushBitbucketBranchAsync_WhenThenAPullRequestIsOpened_ShouldAuditBothWrites()
  {
    var repo = new Factory.Core.Ports.RepositoryRef("ACME", "thermostat");
    await _writer.PushBitbucketBranchAsync("factory", repo, "factory/ACME-101-1", "main", "diff", "ACME-101");
    await _writer.CreateBitbucketPullRequestAsync("factory", repo, new("ACME-101", "report", "factory/ACME-101-1", "main"));

    Assert.Equal([OutboundWriter.BranchPush, OutboundWriter.PullRequest], _audit.Entries.Select(e => e.Action));
  }

  [Fact]
  public async Task PushBitbucketBranchAsync_WhenTheBranchExists_ShouldAuditTheFailureAndRethrow()
  {
    var repo = new Factory.Core.Ports.RepositoryRef("ACME", "thermostat");

    await Assert.ThrowsAsync<InvalidOperationException>(() => _writer.PushBitbucketBranchAsync("factory", repo, "main", "main", "diff", "again"));

    Assert.Equal("bitbucket.push.failed", _audit.Entries.Single().Action);
  }
}
