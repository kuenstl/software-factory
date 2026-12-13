using Factory.Connectors.Fakes;
using Factory.Core.Health;
using Factory.Core.Ports;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  /// <summary>
  /// The health page's connectivity checks and token expiry (REQ-008). Each system registers its own
  /// <see cref="ConnectionCheck"/> where it is wired; <see cref="ConnectionChecks"/> runs them all.
  /// </summary>
  private static void AddHealth(IServiceCollection services)
  {
    services.AddSingleton<ConnectionChecks>();
    services.AddSingleton<TokenExpirySource>();
    services.AddSingleton<TokenReplacement>();
  }

  /// <summary>Adds one connectivity check; <paramref name="probe"/> resolves the client it calls when the check runs.</summary>
  private static void AddConnectionCheck(IServiceCollection services, string system, Func<IServiceProvider, CancellationToken, Task<string>> probe) =>
    services.AddSingleton(sp => new ConnectionCheck(system, ct => probe(sp, ct)));

  /// <summary>Demo mode: every system is an in-memory fake, so each check asks the fake and names it.</summary>
  private static void AddDemoConnectionChecks(IServiceCollection services)
  {
    AddConnectionCheck(services, "Jira", async (sp, ct) =>
      $"in-memory fake (demo mode), {(await sp.GetRequiredService<IIssueTracker>().ListIssuesAsync(DemoData.ProjectKey, ct)).Count} issues in {DemoData.ProjectKey}");
    AddConnectionCheck(services, "Bitbucket", async (sp, ct) =>
      $"in-memory fake (demo mode), {(await sp.GetRequiredService<ISourceControl>().ListBranchesAsync(DemoData.Repository, ct)).Count} branches in {DemoData.Repository}");
    AddConnectionCheck(services, "TeamCity", (_, _) => Task.FromResult("in-memory fake (demo mode) with a simulated build agent"));
    AddConnectionCheck(services, "Agent", (_, _) => Task.FromResult($"{nameof(FakeExecutor)} (demo mode): no agent tool needed"));
  }

  /// <summary>
  /// Real mode: the agent tools the enabled executors use (REQ-008 AC1). Neither tool has a call that
  /// costs nothing, so the check looks at the tool on this machine instead of asking the model.
  /// </summary>
  private static void AddAgentConnectionChecks(IServiceCollection services, CopilotSdkOptions copilot, ClaudeOptions claude)
  {
    if (copilot.Enabled)
    {
      AddConnectionCheck(services, "Copilot", (_, _) => Task.FromResult(AgentCheck(AgentDetection.ThisMachine().Detect(copilot.CliPath, null)[0])));
    }

    if (claude.Enabled && claude.Runtime == ClaudeRuntimeKind.Cli)
    {
      AddConnectionCheck(services, "Claude", (_, _) => Task.FromResult(AgentCheck(AgentDetection.ThisMachine().Detect(null, claude.CliPath)[1])));
    }
    else if (claude.Enabled)
    {
      AddConnectionCheck(services, "Claude", async (sp, ct) =>
      {
        // Throws SecretNotFoundException or SecretUnreadableException; the key itself is never shown.
        await sp.GetRequiredService<Factory.Core.Secrets.ISecretProvider>().GetSecretAsync(claude.ApiKeySecret, ct);
        return $"Anthropic API key '{claude.ApiKeySecret}' is stored and readable; the API is not called";
      });
    }
  }

  /// <summary>What the check says about an agent tool, or why it fails.</summary>
  internal static string AgentCheck(AgentTool tool)
  {
    if (!tool.Found)
    {
      throw new ConnectorException(tool.Name, null, "not found on this machine; install it or set its path");
    }

    if (tool.SignedIn == false)
    {
      throw new ConnectorException(tool.Name, null, $"not signed in at {tool.Path}");
    }

    var version = tool.Version.Length > 0 ? tool.Version : "version unknown";
    return $"{tool.Name} {version} at {tool.Path}" + (tool.SignedIn == true ? ", signed in" : "");
  }
}
