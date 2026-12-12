using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Connectors.GitHub;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.BuildAgent;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  /// <summary>
  /// The real issue tracker that <c>Factory:IssueTracker</c> names (Jira DC from <c>Factory:Jira</c>, REQ-015,
  /// or GitHub Issues, REQ-039), the source control client that <c>Factory:SourceControl</c> names
  /// (Bitbucket DC from <c>Factory:Bitbucket</c>, or GitHub from <c>Factory:GitHub</c>, REQ-032) and the
  /// build server that <c>Factory:BuildServer</c> names (TeamCity from <c>Factory:TeamCity</c>, or GitHub
  /// Actions from <c>Factory:GitHub</c>, REQ-033). Only the named systems are bound and validated. Tokens
  /// come from the registered <see cref="ISecretProvider"/> through <see cref="Factory.Connectors.Http.BearerTokenHandler"/>;
  /// base URLs must be HTTPS. Each system is wired in its own file.
  /// </summary>
  public static IServiceCollection AddFactoryConnectors(this IServiceCollection services, IConfiguration configuration)
  {
    var factory = Bind<FactoryOptions>(configuration, FactoryOptions.Section);
    var repo = new RepositoryRef(factory.Repository.Owner, factory.Repository.Name);
    var usesGitHub = factory.SourceControl == SourceControlSystem.GitHub || factory.BuildServer == BuildServerSystem.GitHubActions
      || factory.IssueTracker == IssueTrackerSystem.GitHubIssues;
    var github = Bind<GitHubOptions>(configuration, GitHubOptions.Section);
    if (factory.IssueTracker == IssueTrackerSystem.Jira)
    {
      AddJira(services, Bind<JiraOptions>(configuration, JiraOptions.Section));
    }
    else
    {
      AddGitHubIssueTracker(services, github, factory.IssueRepositoryOrDefault);
    }

    if (usesGitHub)
    {
      AddGitHubClient(services, github);
    }

    if (factory.SourceControl == SourceControlSystem.GitHub)
    {
      AddGitHub(services, github, repo);
    }
    else
    {
      AddBitbucket(services, Bind<BitbucketOptions>(configuration, BitbucketOptions.Section), repo);
    }

    var executor = Bind<BuildAgentExecutorOptions>(configuration, BuildAgentExecutorOptions.Section);
    if (factory.BuildServer == BuildServerSystem.GitHubActions)
    {
      AddGitHubActions(services, github, repo, executor);
    }
    else
    {
      AddTeamCity(services, Bind<TeamCityOptions>(configuration, TeamCityOptions.Section), executor);
    }

    services.AddBuildAgentExecutor(executor);
    return services;
  }

}
