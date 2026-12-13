using Factory.Core;
using Factory.Core.Health;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// The tokens of the configured systems with the expiry dates recorded beside them in the protected
/// store (REQ-008 AC2, ADR-0078): the required ones and the stored optional ones (ADR-sx4c). Demo mode
/// uses no token, so it lists none. Reads names and dates, never a value.
/// </summary>
public sealed class TokenExpirySource(IOptions<FactoryOptions> options, IConfiguration configuration, SecretStoreProvider store, TimeProvider time)
{
  /// <summary>Today on this machine's clock: a token expires at the end of its last day.</summary>
  public DateOnly Today => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

  public IReadOnlyList<TokenExpiry> List()
  {
    if (options.Value.Mode == FactoryMode.Demo)
    {
      return [];
    }

    // Real mode reads tokens only from the protected store (REQ-031 AC3); another store cannot tell.
    var stored = store.Store as ProtectedSecretStore;
    var names = stored?.Names() ?? [];
    // An optional token that is not stored is not missing: the page leaves it out (ADR-sx4c).
    return RealModeReadiness.SecretsOf(configuration, names)
      .Where(s => s.Required || s.Stored)
      .Select(s => new TokenExpiry(s.Name, s.For, s.Stored, s.Stored ? stored?.ExpiryOf(s.Name) : null, s.Required))
      .ToList();
  }
}
