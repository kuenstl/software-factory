using Factory.Connectors.Http;

namespace Factory.Connectors.TeamCity;

/// <summary>The <c>Factory:TeamCity</c> configuration section. Customer-specific.</summary>
public sealed class TeamCityOptions : ConnectorOptions
{
  public const string Section = "Factory:TeamCity";

  public TeamCityOptions()
  {
    TokenSecret = "teamcity-token";
  }
}
