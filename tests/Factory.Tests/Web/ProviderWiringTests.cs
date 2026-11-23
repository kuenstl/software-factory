using Factory.Connectors.GitHub;
using Factory.Connectors.Jira;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Factory.Tests.Web;

/// <summary>REQ-018: which provider serves each system is configuration only.</summary>
public sealed class ProviderWiringTests
{
  private static Dictionary<string, string?> GitHub(Dictionary<string, string?>? extra = null)
  {
    var settings = new Dictionary<string, string?>
    {
      ["Factory:Providers:Tickets"] = "GitHub",
      ["Factory:Providers:Code"] = "GitHub",
      ["Factory:GitHub:Owner"] = "acme",
      ["Factory:GitHub:Repository"] = "thermostat",
      ["Factory:GitHub:Project:Number"] = "3",
      ["Factory:GitHub:Actions:Enabled"] = "true",
    };
    foreach (var (key, value) in extra ?? [])
    {
      settings[key] = value;
    }

    return settings;
  }

  private static ServiceProvider Build(Dictionary<string, string?> settings)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    var services = new ServiceCollection();
    services.AddSingleton<IConfiguration>(configuration);
    services.Configure<Factory.Core.FactoryOptions>(configuration.GetSection(Factory.Core.FactoryOptions.Section));
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(TimeProvider.System);
    services.AddSingleton<Factory.Core.Audit.IAuditLog>(new NullAudit());
    services.AddSingleton<Factory.Core.Outbound.OutboundWriter>();
    services.AddFactoryConnectors(configuration);
    services.AddSingleton<ITicketBoard, NoBoard>();
    return services.BuildServiceProvider();
  }

  private sealed class NullAudit : Factory.Core.Audit.IAuditLog
  {
    public Task RecordAsync(string actor, string action, string target, string details, CancellationToken ct = default) => Task.CompletedTask;

    public Task<IReadOnlyList<Factory.Core.Domain.AuditEntry>> ListAsync(int max, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Factory.Core.Domain.AuditEntry>>([]);
  }

  [Fact]
  public void AddFactoryConnectors_WhenEverythingIsGitHub_ShouldResolveTheGitHubProvidersAndTheActionsExecutor()
  {
    using var services = Build(GitHub());

    Assert.IsType<GitHubIssueTracker>(services.GetRequiredService<IIssueTracker>());
    Assert.IsType<GitHubSourceControl>(services.GetRequiredService<ISourceControl>());
    Assert.IsType<GitHubActionsClient>(services.GetRequiredService<IWorkflowService>());
    Assert.Contains(services.GetServices<IExecutor>(), e => e.Name == "github-actions");
    Assert.Equal(new RepositoryRef("acme", "thermostat"), services.GetRequiredService<IOptions<Factory.Core.FactoryOptions>>().Value.Repository);
  }

  [Fact]
  public void AddFactoryConnectors_WhenMixingJiraTicketsWithGitHubCode_ShouldUseEach()
  {
    using var services = Build(GitHub(new() { ["Factory:Providers:Tickets"] = "Jira", ["Factory:Jira:BaseUrl"] = "https://jira.example.test", ["Factory:GitHub:Actions:Enabled"] = "false" }));

    Assert.IsType<JiraClient>(services.GetRequiredService<IIssueTracker>());
    Assert.IsType<GitHubSourceControl>(services.GetRequiredService<ISourceControl>());
    Assert.IsType<NoBuildServer>(services.GetRequiredService<IBuildServer>());
  }

  [Theory]
  [InlineData("Factory:GitHub:Owner", "", "Factory:GitHub:Owner is required")]
  [InlineData("Factory:GitHub:Project:Number", "0", "Factory:GitHub:Project:Number is required")]
  [InlineData("Factory:GitHub:BaseUrl", "http://api.github.com", "https://")]
  public void AddFactoryConnectors_WhenAGitHubSettingIsMissing_ShouldRefuseNamingIt(string key, string value, string message) =>
    Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => Build(GitHub(new() { [key] = value }))).Message);

  [Fact]
  public void AddFactoryConnectors_WhenTheProviderIsUnknown_ShouldRefuse() =>
    Assert.ThrowsAny<InvalidOperationException>(() => Build(GitHub(new() { ["Factory:Providers:Tickets"] = "Trello" })));
}
