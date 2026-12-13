using Factory.Connectors.Git;
using Factory.Connectors.GitHub;
using Factory.Connectors.Http;
using Factory.Core;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.BuildAgent;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  /// <summary>The workflow file the build-agent executor dispatches by default (github-actions/factory-ai-run.yml).</summary>
  public const string GitHubActionsWorkflow = "factory-ai-run.yml";

  private const string GitHubHttpClient = "github";

  private static HttpClient GitHubHttp(IServiceProvider sp) => sp.GetRequiredService<IHttpClientFactory>().CreateClient(GitHubHttpClient);

  /// <summary>
  /// The HTTP client of the GitHub REST API (every GitHub system shares it) and GitHub issues as
  /// refinement context (REQ-037), with the same token.
  /// </summary>
  private static void AddGitHubClient(IServiceCollection services, GitHubOptions github)
  {
    var githubUri = github.BaseUri("GitHub");
    services.AddSingleton(github);
    services.AddSingleton(new GuardedSecret(github.TokenSecret));
    services.AddHttpClient(GitHubHttpClient, http => http.BaseAddress = githubUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), github.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<IGitHubIssues>(sp => new GitHubIssuesClient(GitHubHttp(sp), github));
    if (github.TokenSource == GitHubTokenSource.GhCli)
    {
      // The token from the GitHub CLI's sign-in, else the stored one (REQ-039 AC8, ADR-0056).
      DecorateSecretProvider(services, (sp, inner) => new GhCliSecretProvider(inner, github, sp.GetService<TimeProvider>() ?? TimeProvider.System));
    }
  }

  /// <summary>GitHub Issues (REQ-039, ADR-0055): the issues of <c>Factory:IssueRepository</c>, or of the repository the agents change.</summary>
  private static void AddGitHubIssueTracker(IServiceCollection services, GitHubOptions github, RepositoryOptions issues)
  {
    var repo = new RepositoryRef(issues.Owner, issues.Name);
    services.AddTransient<IIssueTracker>(sp => new GitHubIssueTracker(GitHubHttp(sp), github, repo));
    services.Replace(ServiceDescriptor.Singleton(sp => new IssueLinks(new GitHubIssueTracker(GitHubHttp(sp), github, repo).WebUrl)));
    AddConnectionCheck(services, "GitHub Issues", (sp, ct) => new GitHubConnection(GitHubHttp(sp), github).CheckRepositoryAsync(repo, ct));
  }

  /// <summary>GitHub Actions as the build server (REQ-033).</summary>
  private static void AddGitHubActions(IServiceCollection services, GitHubOptions github, RepositoryRef repo, BuildAgentExecutorOptions executor)
  {
    services.AddTransient<IBuildServer>(sp => new GitHubActionsClient(GitHubHttp(sp), github, repo));
    if (executor.Enabled)
    {
      // REQ-008 AC1: the check asks for the workflow the build-agent executor dispatches; without it nothing does.
      AddConnectionCheck(services, "GitHub Actions", (sp, ct) => new GitHubConnection(GitHubHttp(sp), github).CheckWorkflowAsync(repo, executor.BuildTypeId, ct));
    }

    // Dispatch inputs are not secret: the workflow reads the Copilot token from a repository secret.
    executor.SendCopilotToken = false;
    if (executor.BuildTypeId == new BuildAgentExecutorOptions().BuildTypeId)
    {
      executor.BuildTypeId = GitHubActionsWorkflow;
    }
  }

  private static void AddGitHub(IServiceCollection services, GitHubOptions github, RepositoryRef repo)
  {
    github.GitUri();
    services.AddSingleton<IGitPusher>(new GitCliPusher(github));
    services.AddTransient(sp => new GitHubClient(GitHubHttp(sp), github, sp.GetRequiredService<IGitPusher>(), sp.GetRequiredService<ISecretProvider>()));
    services.AddTransient<ISourceControl>(sp => sp.GetRequiredService<GitHubClient>());
    AddConnectionCheck(services, GitHubClient.SystemName, (sp, ct) => new GitHubConnection(GitHubHttp(sp), github).CheckRepositoryAsync(repo, ct));
    services.Replace(ServiceDescriptor.Singleton<ISourceMirror>(sp => new GitSourceMirror(
      sp.GetRequiredService<GitHubClient>().CloneUrl(repo), sp.GetRequiredService<SourceMirrorFolder>().Path,
      sp.GetRequiredService<ISecretProvider>(), github, GitHubClient.SystemName)));
  }

  // Wraps the ISecretProvider registered so far, keeping how it is built.
  private static void DecorateSecretProvider(IServiceCollection services, Func<IServiceProvider, ISecretProvider, ISecretProvider> wrap)
  {
    var registered = services.LastOrDefault(d => d.ServiceType == typeof(ISecretProvider));
    if (registered is null)
    {
      return;
    }

    ISecretProvider Inner(IServiceProvider sp) =>
      registered.ImplementationInstance as ISecretProvider
      ?? (registered.ImplementationFactory is { } factory ? (ISecretProvider)factory(sp) : (ISecretProvider)ActivatorUtilities.CreateInstance(sp, registered.ImplementationType!));
    services.Replace(ServiceDescriptor.Singleton(sp => wrap(sp, Inner(sp))));
  }
}
