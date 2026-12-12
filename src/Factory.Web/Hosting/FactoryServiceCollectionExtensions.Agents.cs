using Factory.Core.Execution;
using Factory.Core.Planning;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Review;
using Factory.Core.Secrets;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  /// <summary>
  /// The agent executors on this machine (REQ-014): Copilot SDK ("copilot-sdk") and Claude
  /// ("claude", ADR-0039), in any mode, each when configured; a run names the one it uses.
  /// They get the secret provider only for their own credential (the Copilot token, the
  /// Anthropic API key); they never see Jira, Bitbucket or TeamCity tokens (QUAL-001).
  /// </summary>
  private static void AddAgentExecutors(IServiceCollection services, IConfiguration configuration, string sourceRepository)
  {
    var copilot = Bind<CopilotSdkOptions>(configuration, CopilotSdkOptions.Section);
    var claude = Bind<ClaudeOptions>(configuration, ClaudeOptions.Section);
    if (copilot.Enabled)
    {
      services.AddSingleton(new GuardedSecret(copilot.TokenSecret));
      services.AddSingleton(copilot);
      services.AddSingleton<CopilotSdkRuntime>();
      services.AddSingleton<IExecutor>(sp => new CopilotSdkExecutor(sp.GetRequiredService<CopilotSdkRuntime>(), copilot, sp.GetRequiredService<TimeProvider>()));
    }

    if (claude.Enabled)
    {
      if (claude.Effort is { } effort)
      {
        ClaudeRuntime.EffortOf(effort); // a misspelt effort stops the start, not the first run
      }

      services.AddSingleton(claude);
      if (claude.Runtime == ClaudeRuntimeKind.ApiKey)
      {
        services.AddSingleton(new GuardedSecret(claude.ApiKeySecret));
        services.AddSingleton<ClaudeRuntime>();
      }
      else
      {
        // The installed Claude CLI and its login (ADR-0060): no key of the factory's to guard.
        services.AddSingleton<ClaudeCliRuntime>();
      }

      services.AddSingleton<IExecutor>(sp => new CopilotSdkExecutor(ClaudeAgent(sp), claude, sp.GetRequiredService<TimeProvider>(), ClaudeRuntime.ExecutorName));
    }

    IAgentRuntime ClaudeAgent(IServiceProvider sp) =>
      claude.Runtime == ClaudeRuntimeKind.ApiKey ? sp.GetRequiredService<ClaudeRuntime>() : sp.GetRequiredService<ClaudeCliRuntime>();

    // The refinement chat, the planning agent (REQ-034) and the review use one agent: Copilot when it is enabled, else Claude.
    if (copilot.Enabled || claude.Enabled)
    {
      AgentOptions chat = copilot.Enabled ? copilot : claude;
      IAgentRuntime Runtime(IServiceProvider sp) => copilot.Enabled ? sp.GetRequiredService<CopilotSdkRuntime>() : ClaudeAgent(sp);
      services.AddSingleton<IRefinementAgent>(sp => new CopilotRefinementAgent(Runtime(sp), chat, sourceRepository));
      // The step writer reads the mirror the check runs on, which it is given per call (REQ-qj87).
      services.AddSingleton<IStepWriter>(sp => new CopilotStepWriter(Runtime(sp), chat));
      services.AddSingleton<IPlanningAgent>(sp => new CopilotPlanningAgent(Runtime(sp), chat, sourceRepository));
      services.AddSingleton<IHunkReviewer>(sp => new CopilotHunkReviewer(Runtime(sp), chat, sourceRepository));
    }
  }
}
