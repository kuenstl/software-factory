namespace Factory.Web.Secrets;

/// <summary>Where secrets come from (<c>Factory:Secrets</c>, QUAL-005).</summary>
public sealed class SecretsOptions
{
  public const string Section = "Factory:Secrets";

  /// <summary><c>Environment</c> (development only), <c>ProtectedFile</c> or <c>Vault</c>.</summary>
  public SecretsProviderKind Provider { get; set; } = SecretsProviderKind.Environment;

  /// <summary>The encrypted secrets file, relative to the content root or absolute.</summary>
  public string File { get; set; } = "App_Data/secrets.json";

  /// <summary>The Data Protection key ring of the secrets file.</summary>
  public string KeysDirectory { get; set; } = "App_Data/secret-keys";

  /// <summary>
  /// The DPAPI-NG protection descriptor the key ring is encrypted to, e.g.
  /// <c>SID=S-1-5-21-…</c> (the gMSA) <c>OR SID=…</c> (the operators' group). Windows only;
  /// required for <c>ProtectedFile</c> outside development.
  /// </summary>
  public string? DpapiNgRule { get; set; }
}

public enum SecretsProviderKind
{
  Environment,
  ProtectedFile,
  Vault,
}
