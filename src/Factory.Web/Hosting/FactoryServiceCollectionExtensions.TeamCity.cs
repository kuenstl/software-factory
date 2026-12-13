using Factory.Connectors.Http;
using Factory.Connectors.TeamCity;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.BuildAgent;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  /// <param name="executor">Names the AI build configuration the connectivity check looks for (REQ-008 AC1).</param>
  private static void AddTeamCity(IServiceCollection services, TeamCityOptions teamCity, BuildAgentExecutorOptions executor)
  {
    var baseUri = teamCity.BaseUri("TeamCity");
    services.AddSingleton(teamCity);
    services.AddSingleton(new GuardedSecret(teamCity.TokenSecret));
    services.AddHttpClient<TeamCityClient>(http => http.BaseAddress = baseUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), teamCity.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<IBuildServer>(sp => sp.GetRequiredService<TeamCityClient>());
    if (executor.Enabled)
    {
      // REQ-008 AC1: the check asks for the AI build configuration the build-agent executor starts; without it nothing does.
      AddConnectionCheck(services, TeamCityClient.SystemName, (sp, ct) => sp.GetRequiredService<TeamCityClient>().CheckBuildTypeAsync(executor.BuildTypeId, ct));
    }
  }
}
