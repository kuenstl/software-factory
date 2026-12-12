using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Connectors.Http;
using Factory.Core;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  private static void AddBitbucket(IServiceCollection services, BitbucketOptions bitbucket, RepositoryRef repo)
  {
    var baseUri = bitbucket.BaseUri("Bitbucket");
    services.AddSingleton(bitbucket);
    services.AddSingleton(new GuardedSecret(bitbucket.TokenSecret));
    services.AddSingleton<IGitPusher>(new GitCliPusher(bitbucket));
    services.AddHttpClient<BitbucketClient>(http => http.BaseAddress = baseUri)
      .AddHttpMessageHandler(() => new RateLimitRetryHandler())
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), bitbucket.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<ISourceControl>(sp => sp.GetRequiredService<BitbucketClient>());
    AddConnectionCheck(services, BitbucketClient.SystemName, (sp, ct) => sp.GetRequiredService<BitbucketClient>().CheckRepositoryAsync(repo, ct));
    // The source mirror fetches with the orchestrator's token (REQ-021, ADR-0023).
    services.Replace(ServiceDescriptor.Singleton<ISourceMirror>(sp => new GitSourceMirror(
      sp.GetRequiredService<BitbucketClient>().CloneUrl(repo), sp.GetRequiredService<SourceMirrorFolder>().Path,
      sp.GetRequiredService<ISecretProvider>(), bitbucket, BitbucketClient.SystemName)));
  }
}
