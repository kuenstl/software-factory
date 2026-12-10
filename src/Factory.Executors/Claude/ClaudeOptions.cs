using Factory.Executors.Copilot;

namespace Factory.Executors.Claude;

/// <summary>The <c>Factory:Executors:Claude</c> configuration section (REQ-014 AC16, ADR-0039).</summary>
public sealed class ClaudeOptions : AgentOptions
{
  public const string Section = "Factory:Executors:Claude";

  /// <summary>The model when neither the run type nor the configuration names one.</summary>
  public const string DefaultModel = "claude-opus-5-5";

  /// <summary>
  /// Secret name of the Anthropic API key. It must be stored: the runtime uses no other key (no
  /// <c>ANTHROPIC_API_KEY</c>, no <c>ant auth login</c> profile), so the key in use is always one the
  /// outbound leak check guards (ADR-0018). Besides the Copilot token, this is the only credential an
  /// executor may hold (QUAL-001); the agent's commands never see it (<see cref="Factory.Core.Secrets.ChildEnvironment"/>).
  /// </summary>
  public string ApiKeySecret { get; set; } = "anthropic-api-key";

  /// <summary>Upper bound of one model answer; the runtime sends requests without streaming, so it stays moderate.</summary>
  public int MaxTokens { get; set; } = 16_000;

  /// <summary>
  /// <c>output_config.effort</c>: <c>low</c>, <c>medium</c>, <c>high</c>, <c>xhigh</c> or <c>max</c>;
  /// <c>null</c> leaves the model's default. Coding runs do best at <c>high</c> or above.
  /// </summary>
  public string? Effort { get; set; } = "high";

  /// <summary>Model calls of one session at most; the run's budget and timeout usually stop it first.</summary>
  public int MaxTurns { get; set; } = 200;

  /// <summary>Upper bound of one shell command the agent runs.</summary>
  public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromMinutes(10);
}
