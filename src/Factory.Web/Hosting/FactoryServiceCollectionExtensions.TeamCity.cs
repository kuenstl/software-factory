using Factory.Connectors.Http;
using Factory.Connectors.TeamCity;
using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  private static void AddTeamCity(IServiceCollection services, TeamCityOptions teamCity)
  {
    var baseUri = teamCity.BaseUri("TeamCity");
    services.AddSingleton(teamCity);
    services.AddSingleton(new GuardedSecret(teamCity.TokenSecret));
    services.AddHttpClient<TeamCityClient>(http => http.BaseAddress = baseUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), teamCity.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<IBuildServer>(sp => sp.GetRequiredService<TeamCityClient>());
  }
}
