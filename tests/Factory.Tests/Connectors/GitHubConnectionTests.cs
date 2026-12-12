using System.Net;
using Factory.Connectors.GitHub;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-008 AC1: the GitHub connectivity checks (endpoints in docs/api-notes/github.md).</summary>
public class GitHubConnectionTests
{
  private static readonly RepositoryRef Acme = new("acme", "thermostat");
  private readonly RecordedHttp _http = new();
  private readonly GitHubConnection _github;

  public GitHubConnectionTests()
  {
    _github = new GitHubConnection(_http.Client("https://api.github.com/"), new GitHubOptions());
  }

  [Fact]
  public async Task CheckRepositoryAsync_WhenTheTokenMayReadTheRepository_ShouldNameItWithTheApiVersion()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat", HttpStatusCode.OK, "github/repository.json");

    Assert.Equal("repository acme/thermostat can be read", await _github.CheckRepositoryAsync(Acme));
    Assert.Equal(new GitHubOptions().ApiVersion, _http.Requests.Single().Headers["X-GitHub-Api-Version"]);
  }

  [Fact]
  public async Task CheckRepositoryAsync_WhenTheRepositoryIsNotVisible_ShouldSayWhich()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat", HttpStatusCode.NotFound, "github/error-404.json");

    var error = await Assert.ThrowsAsync<KeyNotFoundException>(() => _github.CheckRepositoryAsync(Acme));

    Assert.Equal("Repository acme/thermostat does not exist", error.Message);
  }

  [Fact]
  public async Task CheckWorkflowAsync_WhenTheWorkflowIsActive_ShouldNameItsFile()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/actions/workflows/factory-ai-run.yml", HttpStatusCode.OK, "github/workflow.json");

    Assert.Equal("workflow .github/workflows/factory-ai-run.yml is active", await _github.CheckWorkflowAsync(Acme, "factory-ai-run.yml"));
  }

  [Fact]
  public async Task CheckWorkflowAsync_WhenTheWorkflowIsDisabled_ShouldFail()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/actions/workflows/factory-ai-run.yml", HttpStatusCode.OK, "github/workflow-disabled.json");

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _github.CheckWorkflowAsync(Acme, "factory-ai-run.yml"));

    Assert.Equal("GitHub: workflow .github/workflows/factory-ai-run.yml is disabled_manually", error.Message);
  }
}
