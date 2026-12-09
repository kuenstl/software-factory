using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Factory.Core;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Factory.Web.Hosting.Server;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-018, ADR-0037: what a server start needs, who gets in, and HTTPS only.</summary>
public sealed class ServerHostingTests
{
  private static readonly FactoryOptions Protected = new() { Hosting = FactoryHosting.Server, Secrets = SecretStore.Protected };

  private static ServerOptions Complete() => new()
  {
    AllowedGroup = @"CORP\Factory-Users",
    CertificateThumbprint = "AB12",
    KeyProtectionDescriptor = "SID=S-1-5-32-544",
  };

  [Fact]
  public void Problems_WhenEverythingIsSet_ShouldBeEmpty() => Assert.Empty(ServerHosting.Problems(Protected, Complete()));

  [Fact]
  public void Problems_WhenTheSecretsComeFromTheEnvironment_ShouldNameIt()
  {
    var problems = ServerHosting.Problems(new FactoryOptions { Secrets = SecretStore.Environment }, Complete());
    Assert.Contains(problems, p => p.Contains("Factory:Secrets=Environment", StringComparison.Ordinal));
  }

  [Fact]
  public void Problems_WhenNothingIsSet_ShouldNameEverySetting()
  {
    var problems = string.Join('\n', ServerHosting.Problems(Protected, new ServerOptions()));
    Assert.Contains("Factory:Server:AllowedGroup", problems, StringComparison.Ordinal);
    Assert.Contains("Factory:Server:CertificateThumbprint", problems, StringComparison.Ordinal);
    Assert.Contains("Factory:Server:KeyProtectionDescriptor", problems, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(@"CORP\Factory-Users", true)]
  [InlineData(@"CORP\Staff", false)]
  public async Task MembersOnly_WhenAUserIsSignedIn_ShouldAdmitOnlyTheGroup(string group, bool admitted)
  {
    var services = new ServiceCollection().AddLogging().AddAuthorization().BuildServiceProvider();
    var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, @"CORP\alice"), new Claim(ClaimTypes.Role, group)], "Negotiate"));

    var result = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, ServerHosting.MembersOnly(Complete()));

    Assert.Equal(admitted, result.Succeeded);
  }

  [Fact]
  public void KeyProtectionDescriptorOf_WhenTheHostingIsNotAServer_ShouldBeNull()
  {
    var settings = new Dictionary<string, string?> { ["Factory:Hosting"] = "Desktop", ["Factory:Server:KeyProtectionDescriptor"] = "SID=S-1-5-32-544" };
    Assert.Null(ServerOptions.KeyProtectionDescriptorOf(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));

    settings["Factory:Hosting"] = "Server";
    Assert.Equal("SID=S-1-5-32-544", ServerOptions.KeyProtectionDescriptorOf(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));
  }

  [Fact]
  public async Task Open_WhenADpapiNgDescriptorIsGiven_ShouldStillReadWhatItStored()
  {
    // DPAPI-NG applies on Windows only; elsewhere the descriptor must not get in the way.
    using var data = new TempDirectory();
    await ProtectedSecretStore.Open(data.Path, "SID=S-1-5-32-544").SetSecretAsync("jira-token", "value-1");
    Assert.Equal("value-1", await ProtectedSecretStore.Open(data.Path, "SID=S-1-5-32-544").GetSecretAsync("jira-token"));
  }

  [Fact]
  public async Task Listen_WhenTheServerRuns_ShouldAnswerHttpsAndNotPlainHttp()
  {
    using var certificate = SelfSigned();
    var builder = WebApplication.CreateSlimBuilder();
    builder.WebHost.ConfigureKestrel(k => ServerEndpoint.Listen(k, 0, certificate));
    await using var app = builder.Build();
    app.MapGet("/", () => "ok");
    await app.StartAsync();
    var port = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()).Port;

    using var https = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, c, _, _) => c?.Thumbprint == certificate.Thumbprint });
    Assert.Equal("ok", await https.GetStringAsync($"https://localhost:{port}/"));

    using var plain = new HttpClient();
    var answer = await Record.ExceptionAsync(async () =>
    {
      using var response = await plain.GetAsync($"http://localhost:{port}/");
      Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    });
    Assert.True(answer is null or HttpRequestException, answer?.ToString());
    await app.StopAsync();
  }

  [Fact]
  public void Find_WhenTheCertificateIsInTheStore_ShouldReturnItWithItsKey()
  {
    using var certificate = SelfSigned();
    using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
    store.Open(OpenFlags.ReadWrite);
    using var withKey = X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.Exportable);
    store.Add(withKey);
    try
    {
      using var found = ServerCertificate.Find(StoreName.My, StoreLocation.CurrentUser, certificate.Thumbprint.ToLowerInvariant());
      Assert.Equal(certificate.Thumbprint, found.Thumbprint);
      Assert.True(found.HasPrivateKey);
    }
    finally
    {
      store.Remove(withKey);
    }
  }

  [Fact]
  public void Find_WhenNoCertificateHasTheThumbprint_ShouldNameIt()
  {
    var error = Assert.Throws<InvalidOperationException>(() => ServerCertificate.Find(StoreName.My, StoreLocation.CurrentUser, "00 11 22"));
    Assert.Contains("001122", error.Message, StringComparison.Ordinal);
  }

  private static X509Certificate2 SelfSigned()
  {
    using var key = RSA.Create(2048);
    var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var names = new SubjectAlternativeNameBuilder();
    names.AddDnsName("localhost");
    request.CertificateExtensions.Add(names.Build());
    using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    // Reloaded, so the key is usable for TLS on every platform.
    return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null);
  }
}
