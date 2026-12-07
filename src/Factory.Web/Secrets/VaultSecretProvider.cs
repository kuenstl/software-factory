using Factory.Core.Secrets;

namespace Factory.Web.Secrets;

/// <summary>
/// Extension point: the place to connect a vault (HashiCorp Vault, Azure Key Vault, CyberArk …;
/// QUAL-005). It reads nothing: every secret is reported missing with a message saying so, so a
/// factory configured with <c>Provider: Vault</c> starts, shows the problem on the health page, and
/// writes nothing until the vault is connected. Replace <see cref="GetSecretAsync"/> with your
/// vault's client; keep the rule that a value is never logged.
/// </summary>
public sealed class VaultSecretProvider : ISecretProvider
{
  public Task<string> GetSecretAsync(string name, CancellationToken ct = default) =>
    throw new SecretNotFoundException(name + " (the vault provider is a stub; see VaultSecretProvider)");
}
