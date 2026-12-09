using Factory.Core;
using Factory.Executors.BuildAgent;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;

namespace Factory.Web.Hosting;

/// <summary>
/// What real mode (<c>Factory:Mode=Production</c>, REQ-031, ADR-0033) needs before it may start.
/// A setup that would half work, or that would let anyone on this machine drive the real
/// systems with the orchestrator's tokens, stops the start with every problem named.
/// </summary>
public static class RealMode
{
  /// <summary>The problems of a real-mode setup; empty when it may start.</summary>
  public static IReadOnlyList<string> Problems(FactoryOptions factory, CopilotSdkOptions copilot, ClaudeOptions claude, BuildAgentExecutorOptions buildAgent)
  {
    var problems = new List<string>();
    if (factory.Hosting == FactoryHosting.Laptop)
    {
      problems.Add("Factory:Hosting=Laptop signs in every request from this machine as the demo user; use Factory:Hosting=Desktop");
    }

    if (factory.Secrets != SecretStore.Protected)
    {
      problems.Add("Factory:Secrets=Environment is for development only; use Factory:Secrets=Protected and store the tokens with `Factory.Web secrets set <name>`");
    }

    if (!copilot.Enabled && !claude.Enabled)
    {
      problems.Add("Neither Factory:Executors:CopilotSdk:Enabled nor Factory:Executors:Claude:Enabled is true, but the refinement chat and the review need an agent (ADR-0037)");
    }

    if (factory.Hosting == FactoryHosting.Desktop && buildAgent.Enabled)
    {
      problems.Add("Factory:Executors:BuildAgent:Enabled needs a backend the build agents (TeamCity agents or GitHub Actions runners) can reach; a desktop backend listens on loopback only (ADR-0030)");
    }

    return problems;
  }

  /// <summary>Throws when <see cref="Problems"/> names any.</summary>
  public static void EnsureCanStart(FactoryOptions factory, CopilotSdkOptions copilot, ClaudeOptions claude, BuildAgentExecutorOptions buildAgent)
  {
    var problems = Problems(factory, copilot, claude, buildAgent);
    if (problems.Count > 0)
    {
      throw new InvalidOperationException(
        $"Factory:Mode=Production cannot start (REQ-031):{Environment.NewLine}- {string.Join(Environment.NewLine + "- ", problems)}");
    }
  }
}
