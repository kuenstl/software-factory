using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Connectors.GitHub;
using Factory.Connectors.Http;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace Factory.Tests.Web;

/// <summary>REQ-015, QUAL-005, QUAL-010: how the real connectors are put together.</summary>
public class ConnectorWiringTests
{
  private static ServiceProvider Build(Dictionary<string, string?> settings)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddFactoryConnectors(configuration);
    return services.BuildServiceProvider();
  }

  private static Dictionary<string, string?> HttpsSettings() => new()
  {
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
    ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
  };

  [Fact]
  public void AddFactoryConnectors_WhenConfigured_ShouldResolveTheRealClientsBehindThePorts()
  {
    using var services = Build(HttpsSettings());

    Assert.Equal(
      (typeof(JiraClient), typeof(BitbucketClient), typeof(TeamCityClient)),
      (services.GetRequiredService<IIssueTracker>().GetType(), services.GetRequiredService<ISourceControl>().GetType(), services.GetRequiredService<IBuildServer>().GetType()));
  }

  [Fact]
  public void AddFactoryConnectors_WhenConfigured_ShouldSendBitbucketRequestsAgainAfterARateLimit()
  {
    // REQ-015 AC7: Bitbucket's HTTP client gets the 429 retry handler.
    using var services = Build(HttpsSettings());
    var options = services.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(nameof(BitbucketClient));
    var builder = services.GetRequiredService<HttpMessageHandlerBuilder>();

    foreach (var configure in options.HttpMessageHandlerBuilderActions)
    {
      configure(builder);
    }

    Assert.Contains(builder.AdditionalHandlers, h => h is RateLimitRetryHandler);
  }

  [Fact]
  public void AddFactoryConnectors_WhenConfigured_ShouldUseTheDefaultSecretNames()
  {
    using var services = Build(HttpsSettings());

    Assert.Equal(
      ("jira-token", "bitbucket-token", "teamcity-token"),
      (services.GetRequiredService<JiraOptions>().TokenSecret, services.GetRequiredService<BitbucketOptions>().TokenSecret, services.GetRequiredService<TeamCityOptions>().TokenSecret));
  }

  [Fact]
  public void AddFactoryConnectors_WhenConfigured_ShouldMirrorBitbucketInTheDataDirectory()
  {
    // REQ-021: the real connectors replace the demo mirror with one fetched from Bitbucket.
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(HttpsSettings()).Build();
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(new SourceMirrorFolder("/data/mirror"));
    services.AddSingleton<ISourceMirror>(new DemoSourceMirror("/demo", "/data/mirror"));
    services.AddFactoryConnectors(configuration);
    using var provider = services.BuildServiceProvider();

    Assert.IsType<GitSourceMirror>(provider.GetRequiredService<ISourceMirror>());
  }

  [Theory]
  [InlineData("http://jira.example.test")]
  [InlineData("jira.example.test")]
  [InlineData("")]
  public void AddFactoryConnectors_WhenABaseUrlIsNotHttps_ShouldRefuseToStart(string url)
  {
    var settings = HttpsSettings();
    settings["Factory:Jira:BaseUrl"] = url;

    var error = Assert.Throws<InvalidOperationException>(() => Build(settings));

    Assert.Contains("Factory:Jira:BaseUrl must be an absolute https:// URL", error.Message);
  }

  [Fact]
  public void AddFactoryConnectors_WhenAJiraFieldValueIsNotJson_ShouldRefuseToStartNamingIt()
  {
    // REQ-jby9 AC3: a wrong value stops the start, not the first approval.
    var settings = HttpsSettings();
    settings["Factory:Jira:FeatureFields:customfield_10300"] = "Thermostat";

    var error = Assert.Throws<InvalidOperationException>(() => Build(settings));

    Assert.Contains("Factory:Jira:FeatureFields:customfield_10300 must be a JSON value", error.Message);
  }

  [Fact]
  public void AddFactoryConnectors_WhenTheJiraProjectIsCustomised_ShouldBindItsSettings()
  {
    var settings = HttpsSettings();
    settings["Factory:Jira:Jql"] = "statusCategory != Done";
    settings["Factory:Jira:FeatureIssueTypes:0"] = "Story";
    settings["Factory:Jira:FeatureIssueTypes:1"] = "Bug";
    settings["Factory:Jira:FeatureFields:components"] = """[{"name":"Backend"}]""";
    settings["Factory:Jira:Workflow:RunStarted"] = "In Progress";
    using var services = Build(settings);

    var jira = services.GetRequiredService<IIssueTracker>();
    var options = services.GetRequiredService<JiraOptions>();
    Assert.Equal(
      ("Story, Bug", "In Progress", "statusCategory != Done", """[{"name":"Backend"}]"""),
      (string.Join(", ", jira.FeatureIssueTypes), jira.StatusFor(WorkflowStep.RunStarted), options.Jql, options.FeatureFields["components"]));
  }

  private static Dictionary<string, string?> GitHubSettings() => new()
  {
    ["Factory:SourceControl"] = "GitHub",
    ["Factory:Repository:Owner"] = "acme",
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
  };

  private static ServiceProvider BuildWithMirror(Dictionary<string, string?> settings)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(new SourceMirrorFolder("/data/mirror"));
    services.AddSingleton<ISourceMirror>(new DemoSourceMirror("/demo", "/data/mirror"));
    services.AddFactoryConnectors(configuration);
    return services.BuildServiceProvider();
  }

  [Fact]
  public void AddFactoryConnectors_WhenSourceControlIsGitHub_ShouldResolveTheGitHubClientWithoutBitbucketSettings()
  {
    // REQ-032 AC1, AC2: github.com is the default, so the API URL may be left out; Bitbucket is not configured at all.
    using var services = BuildWithMirror(GitHubSettings());

    Assert.IsType<GitHubClient>(services.GetRequiredService<ISourceControl>());
    Assert.IsType<GitSourceMirror>(services.GetRequiredService<ISourceMirror>());
    Assert.Null(services.GetService<BitbucketOptions>());
    Assert.Equal(("github-token", "https://github.com/acme/thermostat.git"),
      (services.GetRequiredService<GitHubOptions>().TokenSecret, services.GetRequiredService<GitHubClient>().CloneUrl(new RepositoryRef("acme", "thermostat"))));
  }

  [Fact]
  public void AddFactoryConnectors_WhenSourceControlIsGitHub_ShouldGuardOnlyTheGitHubToken()
  {
    // REQ-032 AC4: the leak check knows the token of the configured system (ADR-0018).
    using var services = BuildWithMirror(GitHubSettings());

    var guarded = services.GetServices<Factory.Core.Secrets.GuardedSecret>().Select(g => g.Name).Order();

    Assert.Equal(["github-token", "jira-token", "teamcity-token"], guarded);
  }

  [Theory]
  [InlineData("Factory:GitHub:BaseUrl", "http://github.example.test/api/v3")]
  [InlineData("Factory:GitHub:GitUrl", "http://github.example.test")]
  public void AddFactoryConnectors_WhenAGitHubUrlIsNotHttps_ShouldRefuseToStart(string key, string url)
  {
    var settings = GitHubSettings();
    settings[key] = url;

    var error = Assert.Throws<InvalidOperationException>(() => BuildWithMirror(settings));

    Assert.Contains($"{key} must be an absolute https:// URL", error.Message);
  }

  [Fact]
  public void AddFactoryConnectors_WhenGitHubIsUsed_ShouldTakeTheTokenFromTheGitHubCliByDefault()
  {
    // REQ-039 AC8, ADR-0056: gh's sign-in first; the stored token behind it.
    using var services = BuildWithMirror(GitHubSettings());

    Assert.IsType<GhCliSecretProvider>(services.GetRequiredService<ISecretProvider>());
  }

  [Fact]
  public void AddFactoryConnectors_WhenTheTokenSourceIsTheStore_ShouldNotAskTheGitHubCli()
  {
    var settings = GitHubSettings();
    settings["Factory:GitHub:TokenSource"] = "Store";
    using var services = BuildWithMirror(settings);

    Assert.IsType<StaticSecrets>(services.GetRequiredService<ISecretProvider>());
  }

  [Fact]
  public void AddFactoryConnectors_WhenGitHubIsNotUsed_ShouldLeaveTheSecretProviderAlone()
  {
    using var services = Build(HttpsSettings());

    Assert.IsType<StaticSecrets>(services.GetRequiredService<ISecretProvider>());
  }

  private static Dictionary<string, string?> ActionsSettings() => new()
  {
    ["Factory:BuildServer"] = "GitHubActions",
    ["Factory:Repository:Owner"] = "acme",
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
    ["Factory:Executors:BuildAgent:Enabled"] = "true",
    ["Factory:Executors:BuildAgent:OrchestratorUrl"] = "https://factory.example.test",
  };

  private static ServiceProvider BuildForExecutor(Dictionary<string, string?> settings)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(TimeProvider.System);
    services.AddFactoryConnectors(configuration);
    return services.BuildServiceProvider();
  }

  [Fact]
  public void AddFactoryConnectors_WhenTheBuildServerIsGitHubActions_ShouldResolveItWithoutTeamCitySettings()
  {
    // REQ-033 AC1: TeamCity is not configured at all.
    using var services = BuildForExecutor(ActionsSettings());

    Assert.IsType<GitHubActionsClient>(services.GetRequiredService<IBuildServer>());
    Assert.Null(services.GetService<TeamCityOptions>());
    Assert.Equal(["bitbucket-token", "github-token", "jira-token"], services.GetServices<Factory.Core.Secrets.GuardedSecret>().Select(g => g.Name).Where(n => n != "copilot-token").Order());
  }

  [Fact]
  public void AddFactoryConnectors_WhenTheBuildServerIsGitHubActions_ShouldDispatchTheWorkflowWithoutTheCopilotToken()
  {
    // REQ-033 AC3: dispatch inputs are not secret, so the token stays a repository secret.
    using var services = BuildForExecutor(ActionsSettings());

    var options = services.GetRequiredService<Factory.Executors.BuildAgent.BuildAgentExecutorOptions>();

    Assert.Equal((false, "factory-ai-run.yml"), (options.SendCopilotToken, options.BuildTypeId));
  }

  [Fact]
  public void AddFactoryConnectors_WhenTheBuildServerIsTeamCity_ShouldSendTheCopilotTokenAsBefore()
  {
    var settings = ActionsSettings();
    settings.Remove("Factory:BuildServer");
    settings["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test";
    using var services = BuildForExecutor(settings);

    var options = services.GetRequiredService<Factory.Executors.BuildAgent.BuildAgentExecutorOptions>();

    Assert.IsType<TeamCityClient>(services.GetRequiredService<IBuildServer>());
    Assert.Equal((true, "SoftwareFactory_AiRun"), (options.SendCopilotToken, options.BuildTypeId));
  }

  [Fact]
  public void AddFactoryConnectors_WhenSourceControlIsNotSet_ShouldUseBitbucket()
  {
    using var services = Build(HttpsSettings());

    Assert.Null(services.GetService<GitHubOptions>());
    Assert.IsType<BitbucketClient>(services.GetRequiredService<ISourceControl>());
  }

  [Fact]
  public void AddFactoryConnectors_WhenATokenIsInConfiguration_ShouldNotReadIt()
  {
    // Tokens never come from appsettings (QUAL-005): the options only name the secret.
    var settings = HttpsSettings();
    settings["Factory:Jira:Token"] = "leaked";

    using var services = Build(settings);

    Assert.DoesNotContain(typeof(JiraOptions).GetProperties(), p => p.Name == "Token");
  }
}

public class EnvironmentSecretProviderTests
{
  [Theory]
  [InlineData("jira-token", "FACTORY_SECRET_JIRA_TOKEN")]
  [InlineData("bitbucket.token", "FACTORY_SECRET_BITBUCKET_TOKEN")]
  public void VariableName_WhenGivenASecretName_ShouldMapToAnUpperCaseVariable(string name, string variable)
  {
    Assert.Equal(variable, EnvironmentSecretProvider.VariableName(name));
  }

  [Fact]
  public async Task GetSecretAsync_WhenVariableIsMissing_ShouldThrowNamingOnlyTheSecret()
  {
    var error = await Assert.ThrowsAsync<SecretNotFoundException>(() => new EnvironmentSecretProvider().GetSecretAsync("no-such-secret-5d1e"));

    Assert.Equal("no-such-secret-5d1e", error.SecretName);
  }
}

/// <summary>REQ-014: the Copilot SDK executor is registered only when configured.</summary>
public sealed class ExecutorWiringTests
{
  [Fact]
  public void Executors_WhenCopilotSdkIsNotEnabled_ShouldOfferTheFakeAndTheDemoBuildAgentExecutor()
  {
    using var app = new DemoApp();

    var names = app.Services.GetServices<Factory.Core.Execution.IExecutor>().Select(e => e.Name);

    Assert.Equal(["fake", "build-agent"], names);
  }

  [Fact]
  public void Executors_WhenCopilotSdkIsEnabled_ShouldOfferItBesideTheDemoExecutors()
  {
    using var app = new DemoApp { CopilotSdkEnabled = true };

    var names = app.Services.GetServices<Factory.Core.Execution.IExecutor>().Select(e => e.Name).Order();

    Assert.Equal(["build-agent", "copilot-sdk", "fake"], names);
  }
}
