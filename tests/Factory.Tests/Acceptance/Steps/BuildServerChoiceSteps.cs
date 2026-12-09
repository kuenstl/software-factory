using System.Net;
using System.Text.Json;
using Factory.Connectors.GitHub;
using Factory.Connectors.TeamCity;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.BuildAgent;
using Factory.Tests.Connectors;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of BuildServerChoice.feature (REQ-032). One instance per scenario.</summary>
[Binding]
public sealed class BuildServerChoiceSteps : IDisposable
{
  private readonly Dictionary<string, string?> _settings = new()
  {
    ["Factory:Repository:Owner"] = "acme",
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
    ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
    ["Factory:Executors:BuildAgent:Enabled"] = "true",
    ["Factory:Executors:BuildAgent:OrchestratorUrl"] = "https://factory.example.test",
  };

  private readonly RecordedHttp _http = new();
  private ServiceProvider? _services;
  private IReadOnlyList<BuildArtifact> _artifacts = [];

  private GitHubActionsClient Actions => new(_http.Client("https://api.github.com/"), new GitHubOptions(), new RepositoryRef("acme", "thermostat"));

  [Given("the build server is configured as GitHubActions")]
  public void GivenGitHubActions() => _settings["Factory:BuildServer"] = "GitHubActions";

  [Given("no build server is configured")]
  public void GivenNoBuildServer() => _settings.Remove("Factory:BuildServer");

  [When("the orchestrator wires the connectors for the configured build server")]
  public void WhenTheOrchestratorWires()
  {
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(TimeProvider.System);
    services.AddFactoryConnectors(new ConfigurationBuilder().AddInMemoryCollection(_settings).Build());
    _services = services.BuildServiceProvider();
  }

  [Then("the build server port is the GitHub Actions client")]
  public void ThenItIsGitHubActions() => Assert.IsType<GitHubActionsClient>(_services!.GetRequiredService<IBuildServer>());

  [Then("the build server port is the TeamCity client")]
  public void ThenItIsTeamCity() => Assert.IsType<TeamCityClient>(_services!.GetRequiredService<IBuildServer>());

  [Then("the build-agent executor dispatches {word} without the Copilot token")]
  public void ThenTheExecutorDispatches(string workflow)
  {
    var options = _services!.GetRequiredService<BuildAgentExecutorOptions>();
    Assert.Equal((workflow, false), (options.BuildTypeId, options.SendCopilotToken));
  }

  [Given("GitHub Actions accepts a dispatch of {word}")]
  public void GivenADispatch(string workflow) =>
    _http.Expect(HttpMethod.Post, $"/repos/acme/thermostat/actions/workflows/{workflow}/dispatches", HttpStatusCode.OK, "github/dispatch-created.json");

  [When("the factory dispatches {word} on {word} with the bundle link of run {int}")]
  public async Task WhenTheFactoryDispatches(string workflow, string branch, int run) =>
    await Actions.TriggerBuildAsync(workflow, branch, new Dictionary<string, string>
    {
      [BuildAgentExecutor.BundleUrlParameter] = "https://factory.example.test/factory/bundles/one-time",
      [BuildAgentExecutor.RunIdParameter] = run.ToString(System.Globalization.CultureInfo.InvariantCulture),
    });

  [Then("GitHub receives the inputs {word} and {word} on {word}")]
  public void ThenGitHubReceivesTheInputs(string first, string second, string branch)
  {
    using var body = JsonDocument.Parse(_http.Requests.Single().Body!);
    Assert.Equal(branch, body.RootElement.GetProperty("ref").GetString());
    Assert.Equal(new[] { first, second }.Order(), body.RootElement.GetProperty("inputs").EnumerateObject().Select(p => p.Name).Order());
  }

  [Given("workflow run {long} published the artifact {word} with {word}")]
  public void GivenAnArtifact(long run, string name, string file)
  {
    Assert.Equal("factory-out", name); // the artifact of github/artifacts.json
    _http.Expect(HttpMethod.Get, $"/repos/acme/thermostat/actions/runs/{run}/artifacts?per_page=100&page=1", HttpStatusCode.OK, "github/artifacts.json")
       .ExpectBytes(HttpMethod.Get, "/repos/acme/thermostat/actions/artifacts/11/zip", HttpStatusCode.OK, GitHubActionsClientTests.Zip((file, "diff")));
  }

  [When("the factory lists the artifacts of workflow run {long}")]
  public async Task WhenTheFactoryListsTheArtifacts(long run) => _artifacts = await Actions.ListArtifactsAsync(run);

  [Then("it gets {word}")]
  public void ThenItGets(string path) => Assert.Equal(path, Assert.Single(_artifacts).Path);

  public void Dispose() => _services?.Dispose();
}
