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
    _writer = new OutboundWriter(DemoData.CreateJira(new FixedTimeProvider()), _audit);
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

    Assert.Equal("created ACME-105: Add setback", _audit.Entries.Single().Details);
  }

  [Fact]
  public async Task AddJiraCommentAsync_WhenJiraFails_ShouldAuditTheFailureAndRethrow()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _writer.AddJiraCommentAsync("alice", "ACME-999", "x"));

    Assert.Equal("jira.comment.failed", _audit.Entries.Single().Action);
  }
}
