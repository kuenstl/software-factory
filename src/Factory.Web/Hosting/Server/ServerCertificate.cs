using System.Security.Cryptography.X509Certificates;

namespace Factory.Web.Hosting.Server;

/// <summary>The TLS certificate of the server (REQ-018 AC2), found by thumbprint.</summary>
public static class ServerCertificate
{
  /// <summary>The certificate in <c>LocalMachine\My</c>.</summary>
  public static X509Certificate2 FromMachineStore(string thumbprint) => Find(StoreName.My, StoreLocation.LocalMachine, thumbprint);

  /// <exception cref="InvalidOperationException">No certificate with this thumbprint and a private key is in the store.</exception>
  public static X509Certificate2 Find(StoreName name, StoreLocation location, string thumbprint)
  {
    var wanted = thumbprint.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
    using var store = new X509Store(name, location);
    store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
    var found = store.Certificates.Find(X509FindType.FindByThumbprint, wanted, validOnly: false);
    var certificate = found.FirstOrDefault(c => c.HasPrivateKey);
    foreach (var other in found.Where(c => !ReferenceEquals(c, certificate)))
    {
      other.Dispose();
    }

    return certificate ?? throw new InvalidOperationException(
      $@"No certificate with a private key and the thumbprint {wanted} is in {location}\{name} (Factory:Server:CertificateThumbprint, REQ-018).");
  }
}
