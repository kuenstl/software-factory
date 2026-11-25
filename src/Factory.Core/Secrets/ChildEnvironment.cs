using System.Collections;

namespace Factory.Core.Secrets;

/// <summary>
/// The environment of every process that may run code the factory did not write: the agent's
/// runtime, its test command and verification (QUAL-001, QUAL-005, RISK-004). Such a process
/// inherits the orchestrator's environment minus everything that looks like a credential:
/// the development secrets (<see cref="SecretPrefix"/>), any variable whose name contains
/// TOKEN, SECRET, PASSWORD, PASSWD, APIKEY, API_KEY, CREDENTIAL, PRIVATE_KEY or CONNECTIONSTRING,
/// and the helpers through which git or ssh would find credentials.
/// </summary>
public static class ChildEnvironment
{
  /// <summary>The prefix of the development secrets (<c>FACTORY_SECRET_JIRA_TOKEN</c>).</summary>
  public const string SecretPrefix = "FACTORY_SECRET_";

  private static readonly string[] SecretWords = ["TOKEN", "SECRET", "PASSWORD", "PASSWD", "APIKEY", "API_KEY", "CREDENTIAL", "PRIVATE_KEY", "CONNECTIONSTRING"];

  private static readonly string[] CredentialHelpers = ["SSH_AUTH_SOCK", "SSH_ASKPASS", "GIT_ASKPASS"];

  /// <summary>Whether a variable called <paramref name="name"/> is kept from untrusted processes.</summary>
  public static bool IsSecret(string name)
  {
    var upper = name.ToUpperInvariant();
    return upper.StartsWith(SecretPrefix, StringComparison.Ordinal)
      || SecretWords.Any(word => upper.Contains(word, StringComparison.Ordinal))
      || CredentialHelpers.Contains(upper);
  }

  /// <summary>Removes every secret from a process's environment, e.g. <c>ProcessStartInfo.Environment</c>.</summary>
  public static void Scrub(IDictionary<string, string?> environment)
  {
    foreach (var name in environment.Keys.Where(IsSecret).ToList())
    {
      environment.Remove(name);
    }
  }

  /// <summary>This process's environment without its secrets.</summary>
  public static Dictionary<string, string> Current()
  {
    var result = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
    {
      if (entry.Key is string name && entry.Value is string value && !IsSecret(name))
      {
        result[name] = value;
      }
    }

    return result;
  }
}
