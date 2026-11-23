namespace Factory.Core.Secrets;

/// <summary>
/// Extension point: where the orchestrator gets tokens (QUAL-005). Tokens
/// are never read from <c>appsettings.json</c>, never logged and never handed
/// to an executor. Implementations: <c>EnvironmentSecretProvider</c> (development only),
/// <c>ProtectedFileSecretProvider</c> (a file encrypted with ASP.NET Core Data Protection,
/// keys bound to the service account with DPAPI-NG) and <c>VaultSecretProvider</c> (a stub
/// to connect a vault).
/// </summary>
public interface ISecretProvider
{
  /// <summary>The secret called <paramref name="name"/>, e.g. <c>jira-token</c>.</summary>
  /// <exception cref="SecretNotFoundException">No such secret is configured.</exception>
  Task<string> GetSecretAsync(string name, CancellationToken ct = default);

  /// <summary>
  /// When the token expires, as recorded by the operator who stored it (REQ-008 AC2), or
  /// <c>null</c> when nobody recorded it. Never needs the secret's value.
  /// </summary>
  Task<DateOnly?> GetExpiryAsync(string name, CancellationToken ct = default) => Task.FromResult<DateOnly?>(null);
}

/// <summary>A secret is missing. The message names the secret, never a value.</summary>
public sealed class SecretNotFoundException(string name)
  : Exception($"Secret '{name}' is not configured")
{
  public string SecretName { get; } = name;
}
