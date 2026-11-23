namespace Factory.Executors.TeamCity;

/// <summary>
/// The contract between the TeamCityExecutor and the build script <c>teamcity/factory-ai-run.sh</c>:
/// what the bundle zip holds besides the bundle, and which artifacts the build publishes.
/// </summary>
public static class AgentFiles
{
  // In the zip, extracted to .factory/ in the checkout.
  public const string Prompt = "agent/prompt.md";
  public const string CopilotArguments = "agent/copilot-args";
  public const string BaseCommit = "agent/base-commit";
  public const string TestCommand = "agent/test-command";
  public const string TimeoutMinutes = "agent/timeout-minutes";
  public const string TestTimeoutMinutes = "agent/test-timeout-minutes";
  public const string Script = "agent/run.sh";

  /// <summary>teamcity/factory-ai-run.sh, embedded at build time.</summary>
  public static string ScriptText()
  {
    using var stream = typeof(AgentFiles).Assembly.GetManifestResourceStream("Factory.Executors.TeamCity.factory-ai-run.sh")
      ?? throw new InvalidOperationException("The agent script is not embedded");
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd().Replace("\r\n", "\n");
  }

  // Artifacts the build publishes under factory-out/.
  public const string Folder = "factory-out/";
  public const string Patch = Folder + "patch.diff";
  public const string RunReport = Folder + "run-report.md";
  public const string Trajectory = Folder + "trajectory.jsonl";
  public const string Usage = Folder + "usage.json";
  public const string AgentExitCode = Folder + "agent-exit-code";
  public const string TestOutput = Folder + "test-output.txt";
  public const string TestExitCode = Folder + "test-exit-code";

  /// <summary>What the script and the CLI wrote to stderr, e.g. why the base commit could not be checked out.</summary>
  public const string AgentStderr = Folder + "agent-stderr.txt";

  /// <summary>Exit code of <c>timeout</c> when it stopped the agent.</summary>
  public const int TimedOut = 124;
}
