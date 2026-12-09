namespace Factory.Executors.Copilot;

/// <summary>The <c>Factory:Executors:CopilotSdk</c> configuration section.</summary>
public sealed class CopilotSdkOptions : AgentOptions
{
  public const string Section = "Factory:Executors:CopilotSdk";

  /// <summary>Path of the installed Copilot CLI; <c>null</c> uses the runtime bundled with the build.</summary>
  public string? CliPath { get; set; }

  /// <summary>
  /// Secret name of the Copilot token (a GitHub token with Copilot access). When it is not
  /// configured, the logged-in user of the orchestrator's account is used. Besides the Claude
  /// API key (ADR-0037), this is the only token an executor may hold (QUAL-001).
  /// </summary>
  public string TokenSecret { get; set; } = "copilot-token";
}
