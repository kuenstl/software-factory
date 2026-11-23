using Factory.Core.Secrets;

namespace Factory.Web.Hosting;

/// <summary>
/// Demo mode only: the environment's secrets, and a stand-in Copilot token for the simulated
/// TeamCity agent, which never uses it. Every other missing secret stays missing.
/// </summary>
public sealed class DemoSecretProvider(ISecretProvider inner) : ISecretProvider
{
  public const string StandInCopilotToken = "demo-copilot-token-not-a-secret";

  public async Task<string> GetSecretAsync(string name, CancellationToken ct = default)
  {
    try
    {
      return await inner.GetSecretAsync(name, ct);
    }
    catch (SecretNotFoundException) when (name == "copilot-token")
    {
      return StandInCopilotToken;
    }
  }
}
