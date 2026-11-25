using Factory.Connectors.Bitbucket;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
    // REQ-017: the real connectors replace the demo mirror with one fetched from Bitbucket.
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(HttpsSettings()).Build();
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(new SourceMirrorFolder("/data/mirror"));
    services.AddSingleton<ISourceMirror>(new DemoSourceMirror("/demo", "/data/mirror"));
    services.AddFactoryConnectors(configuration);
    using var provider = services.BuildServiceProvider();

    Assert.IsType<BitbucketSourceMirror>(provider.GetRequiredService<ISourceMirror>());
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
  public void Executors_WhenCopilotSdkIsNotEnabled_ShouldOfferTheFakeAndTheDemoTeamCityExecutor()
  {
    using var app = new DemoApp();

    var names = app.Services.GetServices<Factory.Core.Execution.IExecutor>().Select(e => e.Name);

    Assert.Equal(["fake", "teamcity"], names);
  }

  [Fact]
  public void Executors_WhenCopilotSdkIsEnabled_ShouldOfferItBesideTheDemoExecutors()
  {
    using var app = new DemoApp { CopilotSdkEnabled = true };

    var names = app.Services.GetServices<Factory.Core.Execution.IExecutor>().Select(e => e.Name).Order();

    Assert.Equal(["copilot-sdk", "fake", "teamcity"], names);
  }
}
