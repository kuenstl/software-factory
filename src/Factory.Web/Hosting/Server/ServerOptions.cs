using Factory.Core;

namespace Factory.Web.Hosting.Server;

/// <summary>The <c>Factory:Server</c> section: server hosting only (REQ-018, ADR-0037).</summary>
public sealed class ServerOptions
{
  public const string Section = "Factory:Server";

  /// <summary>The Windows service name; the install script creates the service under it.</summary>
  public const string ServiceName = "SoftwareFactory";

  /// <summary>The AD group whose members get in, e.g. <c>CORP\SoftwareFactory-Users</c> (REQ-018 AC3).</summary>
  public string AllowedGroup { get; set; } = "";

  /// <summary>The HTTPS port on every network interface (REQ-018 AC2).</summary>
  public int Port { get; set; } = 443;

  /// <summary>The thumbprint of the TLS certificate in <c>LocalMachine\My</c>.</summary>
  public string CertificateThumbprint { get; set; } = "";

  /// <summary>
  /// The DPAPI-NG protection descriptor of the secret store's keys (REQ-018 AC6), e.g.
  /// <c>SID=&lt;service account SID&gt; OR SID=S-1-5-32-544</c>, so the service account and the
  /// administrators who run <c>secrets set</c> can read them, nobody else. The install script writes it.
  /// </summary>
  public string KeyProtectionDescriptor { get; set; } = "";

  /// <summary>
  /// The DPAPI-NG descriptor of the key ring when the hosting is a server, so the backend and an
  /// administrator's <c>secrets set</c> use the same keys; null for any other hosting.
  /// </summary>
  public static string? KeyProtectionDescriptorOf(IConfiguration configuration) =>
    configuration.GetValue<FactoryHosting>("Factory:Hosting") == FactoryHosting.Server
      ? configuration.GetValue<string>(Section + ":" + nameof(KeyProtectionDescriptor))
      : null;
}
