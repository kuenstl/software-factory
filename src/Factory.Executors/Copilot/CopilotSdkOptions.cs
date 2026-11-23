namespace Factory.Executors.Copilot;

/// <summary>The <c>Factory:Executors:CopilotSdk</c> configuration section.</summary>
public sealed class CopilotSdkOptions
{
  public const string Section = "Factory:Executors:CopilotSdk";

  /// <summary>Registers the executor; off by default because it needs a Copilot login.</summary>
  public bool Enabled { get; set; }

  /// <summary>Path of the installed Copilot CLI; <c>null</c> uses the runtime bundled with the build.</summary>
  public string? CliPath { get; set; }

  /// <summary>Model id; <c>null</c> lets the runtime choose.</summary>
  public string? Model { get; set; }

  /// <summary>Model of the review's second pass (REQ-007 AC4); <c>null</c> uses <see cref="Model"/> with the reordered prompt only.</summary>
  public string? ReviewSecondPassModel { get; set; }

  /// <summary>
  /// Secret name of the Copilot token (a GitHub token with Copilot access). When it is not
  /// configured, the logged-in user of the orchestrator's account is used. This is the only
  /// token an executor may hold (QUAL-001).
  /// </summary>
  public string TokenSecret { get; set; } = "copilot-token";

  /// <summary>Upper bound for the test command after the agent finished.</summary>
  public TimeSpan TestTimeout { get; set; } = TimeSpan.FromMinutes(15);
}
