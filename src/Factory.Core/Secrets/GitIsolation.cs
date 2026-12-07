using System.Diagnostics;

namespace Factory.Core.Secrets;

/// <summary>
/// How the factory starts git (QUAL-001, ADR-0018). Code an agent wrote runs as the orchestrator's
/// account, so it can write that account's <c>~/.gitconfig</c> and a workspace's <c>.git/</c>. Git
/// started through this class therefore reads no global or system configuration, runs no hooks,
/// no file system monitor and no replacement objects, never prompts, and inherits no
/// configuration from the parent's <c>GIT_CONFIG_*</c> variables. Settings git really needs
/// (a proxy, a CA bundle) are passed explicitly by the caller.
/// </summary>
public static class GitIsolation
{
  /// <summary>The null device: git reads no file there.</summary>
  public static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

  /// <summary>Options placed before git's subcommand.</summary>
  public static IReadOnlyList<string> Options =>
    ["-c", "core.hooksPath=" + NullDevice, "-c", "core.fsmonitor=false", "--no-replace-objects"];

  // Variables through which a parent (or an agent's code that started it) could hand git configuration or another repository.
  private static readonly string[] Inherited =
    ["GIT_CONFIG", "GIT_CONFIG_PARAMETERS", "GIT_CONFIG_COUNT", "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY",
     "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE", "GIT_SSH", "GIT_SSH_COMMAND", "GIT_ASKPASS", "GIT_EXTERNAL_DIFF", "GIT_PAGER", "GIT_EDITOR", "GIT_EXEC_PATH", "GIT_TEMPLATE_DIR", "GIT_PROXY_COMMAND"];

  /// <summary>Makes <paramref name="environment"/> (e.g. <c>ProcessStartInfo.Environment</c>) one in which git reads only the repository's own configuration.</summary>
  public static void Apply(IDictionary<string, string?> environment)
  {
    foreach (var name in environment.Keys.Where(IsInherited).ToList())
    {
      environment.Remove(name);
    }

    environment["GIT_CONFIG_GLOBAL"] = NullDevice;
    environment["GIT_CONFIG_NOSYSTEM"] = "1";
    environment["GIT_TERMINAL_PROMPT"] = "0";
  }

  /// <summary>
  /// A start info for <c>git</c> with <see cref="Options"/>, then <paramref name="args"/>, an isolated
  /// environment and redirected output. <paramref name="scrubSecrets"/> also removes the
  /// orchestrator's secrets (<see cref="ChildEnvironment"/>), for git that works on an agent's files.
  /// </summary>
  public static ProcessStartInfo StartInfo(string workingDirectory, IEnumerable<string> args, bool scrubSecrets = true)
  {
    var start = new ProcessStartInfo("git")
    {
      WorkingDirectory = workingDirectory,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
    };
    foreach (var arg in Options.Concat(args))
    {
      start.ArgumentList.Add(arg);
    }

    if (scrubSecrets)
    {
      ChildEnvironment.Scrub(start.Environment);
    }

    Apply(start.Environment);
    return start;
  }

  private static bool IsInherited(string name)
  {
    var upper = name.ToUpperInvariant();
    return Inherited.Contains(upper) || upper.StartsWith("GIT_CONFIG_KEY_", StringComparison.Ordinal) || upper.StartsWith("GIT_CONFIG_VALUE_", StringComparison.Ordinal);
  }
}
