using Factory.Core;
using Factory.Core.Audit;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Replaces a token from the health page (REQ-008 AC5, ADR-sx4c): stores the value and its last
/// valid day in the protected store and records the change in the audit log without the value.
/// Only a token the health page lists for the configured systems is accepted.
/// </summary>
public sealed class TokenReplacement(IOptions<FactoryOptions> options, SecretStoreProvider store, TokenExpirySource tokens, IAuditLog audit)
{
  /// <summary>The audit action of a replaced token.</summary>
  public const string AuditAction = "token.replace";

  /// <summary>Stores <paramref name="value"/> as <paramref name="name"/>.</summary>
  /// <exception cref="InvalidOperationException">Demo mode, or a store other than the protected one.</exception>
  /// <exception cref="KeyNotFoundException">The health page does not list <paramref name="name"/>.</exception>
  /// <exception cref="ArgumentException">The value is empty or has more than one line.</exception>
  public async Task ReplaceAsync(string user, string name, string? value, DateOnly? expiresOn, CancellationToken ct = default)
  {
    if (options.Value.Mode == FactoryMode.Demo)
    {
      throw new InvalidOperationException("Demo mode uses no tokens.");
    }

    if (store.Store is not ProtectedSecretStore protectedStore)
    {
      throw new InvalidOperationException("Tokens can be replaced only in the protected store (Factory:Secrets=Protected).");
    }

    if (tokens.List().All(t => t.Secret != name))
    {
      throw new KeyNotFoundException($"'{name}' is not a token of the configured systems.");
    }

    var trimmed = value?.Trim();
    if (string.IsNullOrEmpty(trimmed))
    {
      throw new ArgumentException("The token is empty.", nameof(value));
    }

    // As `secrets set` reads it: one line (ADR-0078).
    if (trimmed.Contains('\n', StringComparison.Ordinal) || trimmed.Contains('\r', StringComparison.Ordinal))
    {
      throw new ArgumentException("A token is one line.", nameof(value));
    }

    await protectedStore.SetSecretAsync(name, trimmed, expiresOn, ct);
    var date = expiresOn is { } on ? $"valid until {on.ToString(ProtectedSecretStore.DateFormat, System.Globalization.CultureInfo.InvariantCulture)}" : "no expiry date recorded";
    await audit.RecordAsync(user, AuditAction, name, date, ct);
  }
}
