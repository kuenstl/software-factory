namespace Factory.Connectors.Fakes;

/// <summary>Names the fakes use for the factory's service account.</summary>
public static class FakeIdentity
{
  /// <summary>The account the orchestrator writes as (in production: the account whose token it holds).</summary>
  public const string ServiceAccount = "svc-software-factory";
}
