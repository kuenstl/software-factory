using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Executors.Fake;
using Factory.Executors.GitHub;
using Factory.Executors.TeamCity;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-017 AC5: the GitHub Actions executor against the in-memory workflows.</summary>
public sealed class GitHubActionsExecutorTests : IDisposable
{
  private readonly TempDirectory _temp = new();
  private readonly FixedTimeProvider _time = new();
  private readonly InMemoryWorkflows _workflows = DemoData.CreateWorkflows();
  private readonly Audit _audit = new();

  public void Dispose() => _temp.Dispose();

  private sealed class Audit : IAuditLog
  {
    public List<AuditEntry> Entries { get; } = [];

    public Task RecordAsync(string actor, string action, string target, string details, CancellationToken ct = default)
    {
      lock (Entries)
      {
        Entries.Add(new AuditEntry { Actor = actor, Action = action, Target = target, Details = details });
      }

      return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditEntry>> ListAsync(int max, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AuditEntry>>(Entries);
  }

  private GitHubActionsExecutor Executor() => new(
    new OutboundWriter(DemoData.CreateJira(_time), DemoData.CreateBitbucket(_time), DemoData.CreateTeamCity(), new NoBoard(), _workflows, _audit),
    _workflows,
    new GitHubActionsOptions { QueueAllowance = TimeSpan.FromMinutes(5) },
    _time,
    (delay, _) =>
    {
      _time.Advance(delay);
      return Task.CompletedTask;
    });

  private ContextBundle Bundle()
  {
    var folder = Path.Combine(_temp.Path, "bundle");
    var bundle = TestBundles.For("ACME-101") with { Directory = folder, Prompt = "Implement it." };
    bundle = bundle with { Manifest = bundle.Manifest with { PromptVersion = "v2" } };
    Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(folder, BundleFiles.Manifest), JsonSerializer.Serialize(bundle.Manifest, BundleFiles.Json));
    return bundle;
  }

  private static WorkspaceInfo Workspace => new("unused", "main", "abc123");

  // Like upload-artifact: the folder's files without the folder name.
  private void DemoRunner() => _workflows.Runner = async (inputs, zip, ct) =>
  {
    var (ok, files) = await DemoTeamCityAgent.RunBundleAsync(zip!, ct);
    IReadOnlyDictionary<string, byte[]> artifact = files.ToDictionary(f => f.Key[AgentFiles.Folder.Length..], f => f.Value);
    return (ok, new Dictionary<string, IReadOnlyDictionary<string, byte[]>> { ["factory-out"] = artifact });
  };

  [Fact]
  public async Task ExecuteAsync_WhenTheRunnerRunsTheWorkflow_ShouldReturnItsPatchAndTests()
  {
    DemoRunner();

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Equal(FakeExecutor.LoadPatch("ACME-101", "v2"), result.Patch);
    Assert.True(result.Tests.Passed > 0);
  }

  [Fact]
  public async Task ExecuteAsync_WhenDispatching_ShouldPassOnlyTheRunIdAndTheBundleBranch()
  {
    DemoRunner();

    await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(new Dictionary<string, string> { ["run_id"] = "1", ["bundle_branch"] = "factory-bundles/run-1" }, _workflows.InputsOf(5_001));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheRunIsOver_ShouldDeleteTheBundleBranch()
  {
    DemoRunner();

    await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Empty(_workflows.Branches);
    Assert.Equal([OutboundWriter.BranchPush, OutboundWriter.WorkflowDispatch, OutboundWriter.BranchDelete], _audit.Entries.Select(e => e.Action));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBundleIsPublished_ShouldHoldTheBundleAndTheScriptButNoSecret()
  {
    byte[]? published = null;
    _workflows.Runner = (_, zip, _) =>
    {
      published = zip;
      return Task.FromResult<(bool, IReadOnlyDictionary<string, IReadOnlyDictionary<string, byte[]>>)>((false, new Dictionary<string, IReadOnlyDictionary<string, byte[]>>()));
    };

    await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    using var archive = new ZipArchive(new MemoryStream(published!));
    Assert.Contains(archive.Entries, e => e.FullName == AgentFiles.Script);
    Assert.Contains(archive.Entries, e => e.FullName == "bundle/run.json");
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheRunUploadedNothing_ShouldFailSayingTheAgentDidNotRun()
  {
    _workflows.Runner = (_, _, _) => Task.FromResult<(bool, IReadOnlyDictionary<string, IReadOnlyDictionary<string, byte[]>>)>((false, new Dictionary<string, IReadOnlyDictionary<string, byte[]>>()));

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Failed, result.Status);
    Assert.Contains("Run 5001 ended without running the agent", result.Report.Summary);
  }

  [Fact]
  public async Task ExecuteAsync_WhenNoRunnerPicksItUp_ShouldTimeOutAndStillDeleteTheBranch()
  {
    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.TimedOut, result.Status);
    Assert.Empty(_workflows.Branches);
  }
}
