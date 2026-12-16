using System.IO.Compression;
using System.Net;
using System.Text;
using Factory.Connectors.GitHub;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-033: one recorded-response test per GitHub Actions call (endpoints in docs/api-notes/github-actions.md).</summary>
public class GitHubActionsClientTests
{
  private const string Repo = "/repos/acme/thermostat";
  private readonly RecordedHttp _http = new();
  private readonly GitHubActionsClient _actions;

  public GitHubActionsClientTests()
  {
    _actions = new GitHubActionsClient(_http.Client("https://api.github.com/"), new GitHubOptions(), new RepositoryRef("acme", "thermostat"));
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenCalled_ShouldDispatchTheWorkflowOnTheBranchWithInputsAndReturnTheRun()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/actions/workflows/factory-ai-run.yml/dispatches", HttpStatusCode.OK, "github/dispatch-created.json");

    var build = await _actions.TriggerBuildAsync("factory-ai-run.yml", "main", new Dictionary<string, string> { ["factory.bundleUrl"] = "https://factory.example.test/factory/bundles/abc", ["factory.runId"] = "17" });

    Assert.Equal(
      """{"ref":"main","inputs":{"factory_bundleUrl":"https://factory.example.test/factory/bundles/abc","factory_runId":"17"}}""",
      _http.Requests.Single().Body);
    Assert.Equal(new Build(9001, "factory-ai-run.yml", "main", BuildState.Queued, false, "queued"), build);
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenGivenAPassword_ShouldRefuseAndSendNothing()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _actions.TriggerBuildAsync("factory-ai-run.yml", "main", new Dictionary<string, string>(), new Dictionary<string, string> { ["env.COPILOT_GITHUB_TOKEN"] = "secret" }));

    Assert.Contains("repository secret COPILOT_GITHUB_TOKEN", error.Message);
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenTheWorkflowDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/actions/workflows/missing.yml/dispatches", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _actions.TriggerBuildAsync("missing.yml", "main", new Dictionary<string, string>()));
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenGitHubAnswersWithoutARunId_ShouldNameTheApiVersion()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/actions/workflows/factory-ai-run.yml/dispatches", HttpStatusCode.NoContent);

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _actions.TriggerBuildAsync("factory-ai-run.yml", "main", new Dictionary<string, string>()));

    Assert.Contains("Factory:GitHub:ApiVersion", error.Message);
  }

  [Theory]
  [InlineData("github/run-queued.json", BuildState.Queued, false, "queued")]
  [InlineData("github/run-in-progress.json", BuildState.Running, false, "in_progress")]
  [InlineData("github/run-success.json", BuildState.Finished, true, "success")]
  [InlineData("github/run-failure.json", BuildState.Finished, false, "failure")]
  public async Task GetBuildAsync_WhenTheRunExists_ShouldMapStatusAndConclusion(string recorded, BuildState state, bool succeeded, string text)
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/9001", HttpStatusCode.OK, recorded);

    var build = await _actions.GetBuildAsync(9001);

    Assert.Equal(new Build(9001, "factory-ai-run.yml", "main", state, succeeded, text), build);
  }

  [Fact]
  public async Task GetBuildAsync_WhenTheRunDoesNotExist_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/1", HttpStatusCode.NotFound, "github/error-404.json");

    Assert.Null(await _actions.GetBuildAsync(1));
  }

  [Fact]
  public async Task CancelBuildAsync_WhenTheRunIsRunning_ShouldCancelIt()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/9001", HttpStatusCode.OK, "github/run-in-progress.json")
       .Expect(HttpMethod.Post, $"{Repo}/actions/runs/9001/cancel", HttpStatusCode.Accepted);

    await _actions.CancelBuildAsync(9001, "Software Factory: the run did not finish");

    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task CancelBuildAsync_WhenTheRunIsFinished_ShouldLeaveIt()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/9001", HttpStatusCode.OK, "github/run-success.json");

    await _actions.CancelBuildAsync(9001, "x");

    Assert.Single(_http.Requests);
  }

  [Fact]
  public async Task CancelBuildAsync_WhenTheRunDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/1", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _actions.CancelBuildAsync(1, "x"));
  }

  [Fact]
  public async Task ListArtifactsAsync_WhenTheRunPublishedAZip_ShouldListItsFilesUnderTheArtifactNameAndSkipExpiredOnes()
  {
    ExpectArtifacts();

    var artifacts = await _actions.ListArtifactsAsync(9001);

    Assert.Equal(["factory-out/patch.diff", "factory-out/reports/run-report.json"], artifacts.Select(a => a.Path));
    Assert.Equal("*/*", _http.Requests[1].Accept);
  }

  [Fact]
  public async Task DownloadArtifactAsync_WhenListedBefore_ShouldReadTheFileWithoutAnotherDownload()
  {
    ExpectArtifacts();
    await _actions.ListArtifactsAsync(9001);

    var patch = await _actions.DownloadArtifactAsync(9001, "factory-out/patch.diff");

    Assert.Equal("diff --git a/x b/x\n", Encoding.UTF8.GetString(patch));
    Assert.Equal(2, _http.Requests.Count);
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _actions.DownloadArtifactAsync(9001, "factory-out/missing.txt"));
  }

  [Fact]
  public async Task ListArtifactsAsync_WhenTheRunDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/1/artifacts?per_page=100&page=1", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _actions.ListArtifactsAsync(1));
  }

  [Fact]
  public async Task AnyCall_WhenSent_ShouldCarryTheBearerTokenUserAgentAndApiVersion()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/9001", HttpStatusCode.OK, "github/run-queued.json");

    await _actions.GetBuildAsync(9001);

    var request = _http.Requests.Single();
    Assert.Equal(($"Bearer {RecordedHttp.Token}", "software-factory", "2026-03-10"), (request.Authorization, request.Headers["User-Agent"], request.Headers["X-GitHub-Api-Version"]));
  }

  [Fact]
  public async Task ListArtifactsAsync_WhenAFileUnpacksToMoreThanTheFactoryReads_ShouldRefuse()
  {
    // The build ran an agent and its code: a small zip can unpack to any size.
    var large = new string('a', (int)BuildArtifact.MaxSize + 1);
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/9001/artifacts?per_page=100&page=1", HttpStatusCode.OK, "github/artifacts.json")
       .ExpectBytes(HttpMethod.Get, $"{Repo}/actions/artifacts/11/zip", HttpStatusCode.OK, Zip(("trajectory.jsonl", large)));

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _actions.ListArtifactsAsync(9001));

    Assert.Contains("trajectory.jsonl is larger than the 32 MiB", error.Message);
  }

  [Fact]
  public async Task ListArtifactsAsync_WhenTheFilesTogetherAreMoreThanTheFactoryKeeps_ShouldRefuse()
  {
    var file = new string('a', (int)BuildArtifact.MaxSize - 1);
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/9001/artifacts?per_page=100&page=1", HttpStatusCode.OK, "github/artifacts.json")
       .ExpectBytes(HttpMethod.Get, $"{Repo}/actions/artifacts/11/zip", HttpStatusCode.OK, Zip(("a", file), ("b", file), ("c", file), ("d", file), ("e", file)));

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _actions.ListArtifactsAsync(9001));

    Assert.Contains("larger than the 128 MiB", error.Message);
  }

  private void ExpectArtifacts() =>
    _http.Expect(HttpMethod.Get, $"{Repo}/actions/runs/9001/artifacts?per_page=100&page=1", HttpStatusCode.OK, "github/artifacts.json")
       .ExpectBytes(HttpMethod.Get, $"{Repo}/actions/artifacts/11/zip", HttpStatusCode.OK, Zip(("patch.diff", "diff --git a/x b/x\n"), ("reports/", ""), ("reports/run-report.json", "{}")));

  /// <summary>A zip as upload-artifact builds it from the folder factory-out/: the folder's files at the root.</summary>
  internal static byte[] Zip(params (string Name, string Content)[] entries)
  {
    using var memory = new MemoryStream();
    using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
    {
      foreach (var (name, content) in entries)
      {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
      }
    }

    return memory.ToArray();
  }
}
