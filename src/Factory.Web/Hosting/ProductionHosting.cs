using System.Security.Claims;
using Factory.Connectors.Bitbucket;
using Factory.Core;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;
using Factory.Web.Secrets;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;

namespace Factory.Web.Hosting;

/// <summary>Who may use the factory outside demo mode (<c>Factory:Authentication</c>, REQ-008 AC4).</summary>
public sealed class FactoryAuthenticationOptions
{
  public const string Section = "Factory:Authentication";

  /// <summary>The AD group whose members may use the factory: <c>DOMAIN\Group</c> or the group's SID.</summary>
  public string AllowedGroup { get; set; } = "";
}

/// <summary>
/// Production mode (ADR-0017): the real connectors, the Bitbucket source mirror, the configured
/// secrets provider, Windows authentication (Negotiate) restricted to one AD group, HTTPS only.
/// </summary>
public static class ProductionHosting
{
  public const string GroupPolicy = "FactoryUsers";

  public static IServiceCollection AddFactoryProduction(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
  {
    var factory = configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions();
    var copilot = configuration.GetSection(CopilotSdkOptions.Section).Get<CopilotSdkOptions>() ?? new CopilotSdkOptions();
    if (!copilot.Enabled)
    {
      throw new InvalidOperationException("Factory:Mode=Production needs Factory:Executors:CopilotSdk:Enabled=true: refinement and review run on the Copilot SDK.");
    }

    var group = configuration.GetSection(FactoryAuthenticationOptions.Section).Get<FactoryAuthenticationOptions>()?.AllowedGroup;
    if (string.IsNullOrWhiteSpace(group))
    {
      throw new InvalidOperationException("Factory:Mode=Production needs Factory:Authentication:AllowedGroup, the AD group whose members may use the factory.");
    }

    services.AddFactorySecrets(configuration, environment, demo: false);
    services.AddFactoryConnectors(configuration);

    // The mirror lives at Factory:SourceRepository; agents read it and executors clone from it (ADR-0010).
    var folder = Path.GetFullPath(factory.SourceRepository, environment.ContentRootPath);
    if (factory.Providers.Code == CodeProvider.GitHub)
    {
      var github = configuration.GetSection(Factory.Connectors.GitHub.GitHubOptions.Section).Get<Factory.Connectors.GitHub.GitHubOptions>() ?? new();
      services.AddSingleton<ISourceMirror>(sp => new GitSourceMirror(
        Factory.Connectors.GitHub.GitHubSourceControl.CloneUrlOf(github, new RepositoryRef(github.Owner, github.Repository)),
        async ct => await sp.GetRequiredService<ISecretProvider>().GetSecretAsync(github.TokenSecret, ct),
        folder,
        new GitAuth(github.GitUser)));
    }
    else
    {
      var repo = new RepositoryRef(factory.BitbucketProjectKey, factory.BitbucketRepositorySlug);
      var bitbucket = configuration.GetSection(Factory.Connectors.Bitbucket.BitbucketOptions.Section).Get<Factory.Connectors.Bitbucket.BitbucketOptions>() ?? new();
      services.AddSingleton<ISourceMirror>(sp => new GitSourceMirror(
        BitbucketClient.CloneUrlOf(bitbucket, repo),
        async ct => await sp.GetRequiredService<ISecretProvider>().GetSecretAsync(bitbucket.TokenSecret, ct),
        folder));
    }

    services.AddHostedService<StartupSync>();
    services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
    services.AddAuthorizationBuilder()
      .AddPolicy(GroupPolicy, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => IsMember(c.User, group)));
    return services;
  }

  /// <summary>Member of the group, by name (<c>IsInRole</c>, Windows) or by SID (<c>groupsid</c> claims).</summary>
  public static bool IsMember(ClaimsPrincipal user, string group) =>
    user.IsInRole(group) || user.HasClaim(c => c.Type == ClaimTypes.GroupSid && string.Equals(c.Value, group, StringComparison.OrdinalIgnoreCase));

  /// <summary>
  /// Secrets (QUAL-005): <c>Environment</c> only in demo mode or a development environment,
  /// <c>ProtectedFile</c> with a DPAPI-NG rule (the rule may be left out only in development),
  /// or the <c>Vault</c> stub. Demo mode adds a stand-in Copilot token for the simulated agent.
  /// </summary>
  public static IServiceCollection AddFactorySecrets(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment, bool demo)
  {
    var options = configuration.GetSection(SecretsOptions.Section).Get<SecretsOptions>() ?? new SecretsOptions();
    ISecretProvider provider = options.Provider switch
    {
      SecretsProviderKind.Environment when demo || environment.IsDevelopment() => new EnvironmentSecretProvider(),
      SecretsProviderKind.Environment => throw new InvalidOperationException(
        "Factory:Secrets:Provider=Environment is for development only; use ProtectedFile or Vault (docs/deploy-windows.md)."),
      SecretsProviderKind.ProtectedFile => OpenProtectedFile(options, environment, AccessAccounts(configuration)),
      _ => new VaultSecretProvider(),
    };
    services.AddSingleton(demo ? new DemoSecretProvider(provider) : provider);
    return services;
  }

  /// <summary>The service account and the operators' group, which keep access to restricted files.</summary>
  public static IReadOnlyList<string?> AccessAccounts(IConfiguration configuration)
  {
    var factory = configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions();
    return [factory.ServiceAccountSid, factory.OperatorsGroupSid];
  }

  /// <summary>The protected file as configured; also used by the <c>secrets</c> command.</summary>
  /// <param name="alsoAllowed">SIDs that keep access to the key ring and the file.</param>
  public static ProtectedFileSecretProvider OpenProtectedFile(SecretsOptions options, IHostEnvironment environment, IReadOnlyList<string?> alsoAllowed)
  {
    if (string.IsNullOrWhiteSpace(options.DpapiNgRule) && !environment.IsDevelopment())
    {
      throw new InvalidOperationException("Factory:Secrets:DpapiNgRule is required for ProtectedFile, e.g. \"SID=<the gMSA's SID>\" (docs/deploy-windows.md).");
    }

    var keys = Path.GetFullPath(options.KeysDirectory, environment.ContentRootPath);
    Directory.CreateDirectory(keys);
    // Not fatal: the key ring is encrypted anyway; the health page and the log show the problem.
    FilePermissions.TryRestrictToOwner(keys, alsoAllowed);
    var rule = string.IsNullOrWhiteSpace(options.DpapiNgRule) ? null : options.DpapiNgRule;
    return new ProtectedFileSecretProvider(Path.GetFullPath(options.File, environment.ContentRootPath), ProtectedFileSecretProvider.Protection(keys, rule), alsoAllowed);
  }

  /// <summary>Outside demo mode only HTTPS requests are served (QUAL-010); <c>/healthz</c> stays reachable for probes.</summary>
  public static IApplicationBuilder UseHttpsOnly(this IApplicationBuilder app) => app.Use(async (context, next) =>
  {
    if (!context.Request.IsHttps && !context.Request.Path.Equals("/healthz", StringComparison.OrdinalIgnoreCase))
    {
      context.Response.StatusCode = StatusCodes.Status403Forbidden;
      await context.Response.WriteAsync("The Software Factory is served over HTTPS only.");
      return;
    }

    await next();
  });
}
