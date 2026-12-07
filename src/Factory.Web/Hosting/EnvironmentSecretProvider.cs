using Factory.Core.Secrets;

namespace Factory.Web.Hosting;

/// <summary>
/// Development only (QUAL-005): reads secret <c>jira-token</c> from the
/// environment variable <c>FACTORY_SECRET_JIRA_TOKEN</c>. Production uses the
/// <c>ProtectedFileSecretProvider</c> or the vault stub; startup refuses this one there.
/// </summary>
public sealed class EnvironmentSecretProvider : ISecretProvider
{
  public const string Prefix = "FACTORY_SECRET_";

  public Task<string> GetSecretAsync(string name, CancellationToken ct = default)
  {
    var value = Environment.GetEnvironmentVariable(VariableName(name));
    return string.IsNullOrEmpty(value) ? throw new SecretNotFoundException(name) : Task.FromResult(value);
  }

  /// <summary><c>jira-token</c> becomes <c>FACTORY_SECRET_JIRA_TOKEN</c>.</summary>
  public static string VariableName(string name) =>
    Prefix + new string(name.Select(c => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_').ToArray());
}
