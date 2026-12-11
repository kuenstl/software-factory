using Factory.Executors.Copilot;

namespace Factory.Executors.Claude;

/// <summary>Which Claude runtime an enabled Claude executor uses (REQ-014 AC17, ADR-0060).</summary>
public enum ClaudeRuntimeKind
{
  /// <summary>The installed <c>claude</c> command-line tool, headless, with the login it already holds.</summary>
  Cli,

  /// <summary>The Anthropic API with the stored <see cref="ClaudeOptions.ApiKeySecret"/> (ADR-0039).</summary>
  ApiKey,
}

/// <summary>The <c>Factory:Executors:Claude</c> configuration section (REQ-014 AC16, AC17, ADR-0039, ADR-0060).</summary>
public sealed class ClaudeOptions : AgentOptions
{
  public const string Section = "Factory:Executors:Claude";

  /// <summary>
  /// <see cref="ClaudeRuntimeKind.Cli"/> reuses the login of the installed Claude CLI and needs no key;
  /// <see cref="ClaudeRuntimeKind.ApiKey"/> needs <see cref="ApiKeySecret"/> stored. The default stays the
  /// API key, so a configuration from before ADR-0060 runs as it did; the first-run wizard chooses the CLI.
  /// </summary>
  public ClaudeRuntimeKind Runtime { get; set; } = ClaudeRuntimeKind.ApiKey;

  /// <summary>Path of the installed Claude CLI for <see cref="ClaudeRuntimeKind.Cli"/>; <c>null</c> finds <c>claude</c> on the PATH.</summary>
  public string? CliPath { get; set; }

  /// <summary>The model when neither the run type nor the configuration names one.</summary>
  public const string DefaultModel = "claude-opus-5-5";

  /// <summary>Through the API key the runtime asks for <see cref="DefaultModel"/>; the Claude CLI chooses its own.</summary>
  public override string? RuntimeDefaultModel => Runtime == ClaudeRuntimeKind.ApiKey ? DefaultModel : null;

  /// <summary>
  /// Secret name of the Anthropic API key, for <see cref="ClaudeRuntimeKind.ApiKey"/>. It must be stored: the runtime uses no other key (no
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
