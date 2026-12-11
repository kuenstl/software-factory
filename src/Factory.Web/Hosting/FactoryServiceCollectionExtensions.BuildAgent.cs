using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.BuildAgent;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  /// <summary>
  /// The BuildAgentExecutor (REQ-014 AC2) and the one-time bundle links it hands out. In demo mode it
  /// always runs, against the fake TeamCity; otherwise when <c>Factory:Executors:BuildAgent:Enabled</c>.
  /// </summary>
  public static IServiceCollection AddBuildAgentExecutor(this IServiceCollection services, BuildAgentExecutorOptions options)
  {
    if (!options.Enabled)
    {
      return services;
    }

    var url = new Uri(options.OrchestratorUrl, UriKind.Absolute);
    if (url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback)
    {
      // The link is a bearer credential for the bundle: it must not travel in clear text.
      throw new InvalidOperationException($"Factory:Executors:BuildAgent:OrchestratorUrl must be https:// (got {options.OrchestratorUrl})");
    }

    if (options.LinkLifetime < options.QueueAllowance)
    {
      throw new InvalidOperationException(
        $"Factory:Executors:BuildAgent:LinkLifetime ({options.LinkLifetime}) must be at least QueueAllowance ({options.QueueAllowance}): a queued build downloads its bundle when it starts");
    }

    services.AddSingleton(options);
    services.AddSingleton(new GuardedSecret(options.CopilotTokenSecret));
    services.AddSingleton<IExecutor>(sp => new BuildAgentExecutor(
      sp.GetRequiredService<OutboundWriter>(), sp.GetRequiredService<IBuildServer>(), sp.GetRequiredService<BundleLinks>(),
      sp.GetRequiredService<ISecretProvider>(), options, sp.GetRequiredService<TimeProvider>()));
    return services;
  }
}
