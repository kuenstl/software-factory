namespace Factory.Core.Secrets;

/// <summary>
/// Extension point: where the orchestrator gets tokens (QUAL-005). Tokens
/// are never read from <c>appsettings.json</c>, never logged and never handed
/// to an executor. Implementations: environment variables (dev only) now;
/// a DPAPI-NG file bound to the gMSA and a vault stub in milestone 9.
/// </summary>
public interface ISecretProvider
{
  /// <summary>The secret called <paramref name="name"/>, e.g. <c>jira-token</c>.</summary>
  /// <exception cref="SecretNotFoundException">No such secret is configured.</exception>
  Task<string> GetSecretAsync(string name, CancellationToken ct = default);
}

/// <summary>
/// A secret is stored but cannot be read, e.g. its key ring is lost or another user stored it.
/// The message names the secret, never a value.
/// </summary>
public sealed class SecretUnreadableException(string name, string reason, Exception? inner = null)
  : Exception($"Secret '{name}' cannot be decrypted: {reason}. Store it again.", inner)
{
  public string SecretName { get; } = name;
}

/// <summary>A secret is missing. The message names the secret, never a value.</summary>
public sealed class SecretNotFoundException(string name, string? hint = null)
  : Exception($"Secret '{name}' is not configured" + (hint is null ? "" : $": {hint}"))
{
  public string SecretName { get; } = name;
}
