using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Core.Secrets;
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

    public Task<AuditPage> PageAsync(long? from, int pageSize, CancellationToken ct = default) => Task.FromResult(new AuditPage(Entries, null));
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

    Assert.Equal("created ACME-109: Add setback", _audit.Entries.Single().Details);
  }

  [Fact]
  public async Task AddJiraCommentAsync_WhenJiraFails_ShouldAuditTheFailureAndRethrow()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _writer.AddJiraCommentAsync("alice", "ACME-999", "x"));

    Assert.Equal("jira.comment.failed", _audit.Entries.Single().Action);
  }

  [Fact]
  public async Task PushRepositoryBranchAsync_WhenThenAPullRequestIsOpened_ShouldAuditBothWrites()
  {
    var repo = new Factory.Core.Ports.RepositoryRef("ACME", "thermostat");
    await _writer.PushRepositoryBranchAsync("factory", repo, "factory/ACME-101-1", "main", "diff", "ACME-101");
    await _writer.OpenPullRequestAsync("factory", repo, new("ACME-101", "report", "factory/ACME-101-1", "main"));

    Assert.Equal([OutboundWriter.BranchPush, OutboundWriter.PullRequest], _audit.Entries.Select(e => e.Action));
  }

  [Fact]
  public async Task PushRepositoryBranchAsync_WhenTheBranchExists_ShouldAuditTheFailureAndRethrow()
  {
    var repo = new Factory.Core.Ports.RepositoryRef("ACME", "thermostat");

    await Assert.ThrowsAsync<InvalidOperationException>(() => _writer.PushRepositoryBranchAsync("factory", repo, "main", "main", "diff", "again"));

    Assert.Equal("scm.push.failed", _audit.Entries.Single().Action);
  }

  private const string BitbucketToken = "bb-token-4f1c9e2a";

  private sealed class OneSecret : ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) =>
      name == "bitbucket-token" ? Task.FromResult(BitbucketToken) : throw new SecretNotFoundException(name);
  }

  private OutboundWriter GuardedWriter(InMemoryBitbucket bitbucket) =>
    new(DemoData.CreateJira(new FixedTimeProvider()), bitbucket, DemoData.CreateTeamCity(), _audit,
      new SecretLeakCheck([new OneSecret()], [new GuardedSecret("bitbucket-token"), new GuardedSecret("jira-token")]));

  [Fact]
  public async Task PushRepositoryBranchAsync_WhenThePatchContainsAGuardedSecret_ShouldPushNothingAndAuditTheRefusal()
  {
    // ADR-0018: the agent's code read the token and put it into a file of its patch.
    var bitbucket = DemoData.CreateBitbucket(new FixedTimeProvider());
    var repo = new Factory.Core.Ports.RepositoryRef("ACME", "thermostat");

    var error = await Assert.ThrowsAsync<SecretLeakException>(() =>
      GuardedWriter(bitbucket).PushRepositoryBranchAsync("factory", repo, "factory/ACME-101-1", "main", $"+// {BitbucketToken}\n", "ACME-101"));

    var branches = await bitbucket.ListBranchesAsync(repo);
    Assert.Equal(("bitbucket-token", false), (error.SecretName, branches.Any(b => b.Name == "factory/ACME-101-1")));
    Assert.Equal("scm.push.failed", _audit.Entries.Single().Action);
    Assert.DoesNotContain(BitbucketToken, _audit.Entries.Single().Details);
  }

  [Fact]
  public async Task OpenPullRequestAsync_WhenTheDescriptionHoldsTheSecretBase64Encoded_ShouldRefuse()
  {
    var encoded = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(BitbucketToken));

    await Assert.ThrowsAsync<SecretLeakException>(() =>
      GuardedWriter(DemoData.CreateBitbucket(new FixedTimeProvider())).OpenPullRequestAsync("factory", new("ACME", "thermostat"), new("t", $"Summary: {encoded}", "factory/x", "main")));
  }

  [Fact]
  public async Task AddJiraCommentAsync_WhenNoGuardedSecretIsInTheText_ShouldWrite()
  {
    await GuardedWriter(DemoData.CreateBitbucket(new FixedTimeProvider())).AddJiraCommentAsync("alice", "ACME-101", "hello");

    Assert.Equal("jira.comment", _audit.Entries.Single().Action);
  }
}
