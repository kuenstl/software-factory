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
    _writer = new OutboundWriter(DemoData.CreateJira(new FixedTimeProvider()), DemoData.CreateBitbucket(new FixedTimeProvider()), DemoData.CreateTeamCity(), new Factory.Core.Ports.NoBoard(), new Factory.Core.Ports.NoWorkflows(), _audit);
  }

  [Fact]
  public async Task CommentOnTicketAsync_WhenItWorks_ShouldAuditActorActionAndTarget()
  {
    await _writer.CommentOnTicketAsync("alice", "ACME-101", "hello");

    Assert.Equal(("alice", OutboundWriter.TicketComment, "ACME-101"), (_audit.Entries.Single().Actor, _audit.Entries.Single().Action, _audit.Entries.Single().Target));
  }

  [Fact]
  public async Task CreateTicketSubTaskAsync_WhenItWorks_ShouldAuditTheNewKey()
  {
    await _writer.CreateTicketSubTaskAsync("alice", "ACME-101", "Add setback", "");

    Assert.Equal("Jira: created ACME-105: Add setback", _audit.Entries.Single().Details);
  }

  [Fact]
  public async Task CommentOnTicketAsync_WhenJiraFails_ShouldAuditTheFailureAndRethrow()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _writer.CommentOnTicketAsync("alice", "ACME-999", "x"));

    Assert.Equal("ticket.comment.failed", _audit.Entries.Single().Action);
  }

  [Fact]
  public async Task PushCodeBranchAsync_WhenThenAPullRequestIsOpened_ShouldAuditBothWrites()
  {
    var repo = new Factory.Core.Ports.RepositoryRef("ACME", "thermostat");
    await _writer.PushCodeBranchAsync("factory", repo, "factory/ACME-101-1", "main", "diff", "ACME-101");
    await _writer.OpenPullRequestAsync("factory", repo, new("ACME-101", "report", "factory/ACME-101-1", "main"));

    Assert.Equal([OutboundWriter.BranchPush, OutboundWriter.PullRequest], _audit.Entries.Select(e => e.Action));
  }

  [Fact]
  public async Task PushCodeBranchAsync_WhenTheBranchExists_ShouldAuditTheFailureAndRethrow()
  {
    var repo = new Factory.Core.Ports.RepositoryRef("ACME", "thermostat");

    await Assert.ThrowsAsync<InvalidOperationException>(() => _writer.PushCodeBranchAsync("factory", repo, "main", "main", "diff", "again"));

    Assert.Equal("code.push.failed", _audit.Entries.Single().Action);
  }
}
