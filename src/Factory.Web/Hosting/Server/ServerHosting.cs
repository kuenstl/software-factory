using Factory.Core;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Factory.Web.Hosting.Server;

/// <summary>
/// <c>Factory:Hosting=Server</c> (REQ-018, ADR-0021, ADR-0037): the backend as a Windows Service on a
/// team server. It listens on HTTPS only, signs people in with Windows authentication and lets only
/// the members of <see cref="ServerOptions.AllowedGroup"/> in: anonymous requests get 401, everyone
/// else 403. The audit log records the signed-in Windows user (<c>FactoryApi.UserOf</c>).
/// </summary>
public static class ServerHosting
{
  /// <summary>What a server start needs; empty when it may start.</summary>
  public static IReadOnlyList<string> Problems(FactoryOptions factory, ServerOptions server)
  {
    var problems = new List<string>();
    if (string.IsNullOrWhiteSpace(server.AllowedGroup))
    {
      problems.Add("Factory:Server:AllowedGroup is empty: name the AD group whose members may use the factory");
    }

    if (string.IsNullOrWhiteSpace(server.CertificateThumbprint))
    {
      problems.Add(@"Factory:Server:CertificateThumbprint is empty: the server serves HTTPS only, with a certificate from LocalMachine\My");
    }

    if (factory.Secrets != SecretStore.Protected)
    {
      problems.Add("Factory:Secrets=Environment is for development only; a server uses Factory:Secrets=Protected");
    }
    else if (string.IsNullOrWhiteSpace(server.KeyProtectionDescriptor))
    {
      problems.Add("Factory:Server:KeyProtectionDescriptor is empty: the secret store's keys are protected with DPAPI-NG for the service account");
    }

    return problems;
  }

  /// <summary>The policy every endpoint needs unless it says otherwise: a signed-in member of the group.</summary>
  public static AuthorizationPolicy MembersOnly(ServerOptions server) =>
    new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireRole(server.AllowedGroup).Build();

  public static WebApplicationBuilder AddServerHosting(this WebApplicationBuilder builder, FactoryOptions factory)
  {
    var server = builder.Configuration.GetSection(ServerOptions.Section).Get<ServerOptions>() ?? new ServerOptions();
    var problems = Problems(factory, server);
    if (problems.Count > 0)
    {
      throw new InvalidOperationException(
        $"Factory:Hosting=Server cannot start (REQ-018):{Environment.NewLine}- {string.Join(Environment.NewLine + "- ", problems)}");
    }

    // Does nothing when the process is not started by the service control manager.
    builder.Services.AddWindowsService(o => o.ServiceName = ServerOptions.ServiceName);
    builder.WebHost.ConfigureKestrel(kestrel =>
      ServerEndpoint.Listen(kestrel, server.Port, ServerCertificate.FromMachineStore(server.CertificateThumbprint)));
    builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
    return builder;
  }
}

/// <summary>The server's only endpoint: HTTPS on every interface.</summary>
public static class ServerEndpoint
{
  public static void Listen(KestrelServerOptions kestrel, int port, System.Security.Cryptography.X509Certificates.X509Certificate2 certificate) =>
    kestrel.ListenAnyIP(port, listen =>
    {
      // UNVERIFIED: Negotiate is documented as unsupported over HTTP/2 (learn.microsoft.com was not
      // reachable to confirm), so the endpoint offers HTTP/1.1 only.
      listen.Protocols = HttpProtocols.Http1;
      listen.UseHttps(certificate);
    });
}
