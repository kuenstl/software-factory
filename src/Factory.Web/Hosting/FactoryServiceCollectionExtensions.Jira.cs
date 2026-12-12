using Factory.Connectors.Http;
using Factory.Connectors.Jira;
using Factory.Core;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  private static void AddJira(IServiceCollection services, JiraOptions jira)
  {
    // Validated now, so a wrong or non-HTTPS URL or field setting stops the start instead of the first night run.
    var jiraUri = jira.BaseUri("Jira");
    if (jira.Problems() is { Count: > 0 } problems)
    {
      throw new InvalidOperationException(string.Join("; ", problems));
    }

    services.AddSingleton(jira);
    services.AddSingleton(new GuardedSecret(jira.TokenSecret));
    services.AddHttpClient<JiraClient>(http => http.BaseAddress = jiraUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), jira.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<IIssueTracker>(sp => sp.GetRequiredService<JiraClient>());
    services.Replace(ServiceDescriptor.Singleton(new IssueLinks(key => JiraClient.BrowseUrl(jiraUri, key))));
    // REQ-jby9 AC7: the sign-in, then whether the project takes the issues the factory creates.
    AddConnectionCheck(services, JiraClient.SystemName, (sp, ct) =>
      sp.GetRequiredService<JiraClient>().CheckProjectAsync(sp.GetRequiredService<IOptions<FactoryOptions>>().Value.TrackerProject, ct));
  }
}
