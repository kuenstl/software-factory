using Factory.Core.Bundles;

namespace Factory.Executors.TeamCity;

/// <summary>
/// The Copilot CLI command line of a headless run on a TeamCity agent (REQ-014 AC2).
/// Verified against Copilot CLI 1.0.112 (<c>copilot --help</c>, <c>copilot help permissions</c>,
/// <c>copilot help environment</c>; docs/api-notes.md).
/// </summary>
public static class CopilotCli
{
  /// <summary>The CLI reads its token from this environment variable (first in its order of precedence).</summary>
  public const string TokenVariable = "COPILOT_GITHUB_TOKEN";

  /// <summary>Where the build script tells the CLI to write its usage statistics.</summary>
  public const string UsageFile = ".factory/out/usage.json";

  /// <summary>Always passed, whatever the run type says: no questions, no updates, no MCP, no temp folder, the token hidden from the shell.</summary>
  public static readonly IReadOnlyList<string> Fixed =
  [
    "--no-ask-user",
    "--no-auto-update",
    "--disable-builtin-mcps",
    "--disallow-temp-dir",
    $"--secret-env-vars={TokenVariable}",
    "--output-format=json",
    $"--usage-output-file={UsageFile}",
    "--deny-tool=shell(git push)",
    "--deny-tool=memory",
    "--deny-tool=write(.git/**)",
  ];

  /// <summary>
  /// One argument per element. The factory's tool patterns are the CLI's rule syntax
  /// (<c>read</c>, <c>write</c>, <c>shell(dotnet test)</c>, <c>url</c>); <c>mcp</c> has no rule of its own:
  /// MCP servers are disabled and never allowed.
  /// </summary>
  /// <exception cref="ArgumentException">A pattern is not one the factory knows, or contains a line break.</exception>
  public static IReadOnlyList<string> Arguments(RunManifest manifest, string? model)
  {
    var args = new List<string>(Fixed);
    args.AddRange(manifest.AllowedTools.Where(t => t != "mcp").Select(t => "--allow-tool=" + Checked(t)));
    args.AddRange(manifest.DeniedTools.Where(t => t != "mcp").Select(t => "--deny-tool=" + Checked(t)));
    if (!string.IsNullOrWhiteSpace(model))
    {
      args.Add("--model=" + Checked(model));
    }

    return args;
  }

  private static string Checked(string value)
  {
    var known = value is "read" or "write" or "url" or "memory"
      || value.StartsWith("shell(", StringComparison.Ordinal) || value.StartsWith("read(", StringComparison.Ordinal)
      || value.StartsWith("write(", StringComparison.Ordinal) || value.StartsWith("url(", StringComparison.Ordinal);
    if (value.Any(char.IsControl) || (!known && value.Contains('(')))
    {
      throw new ArgumentException($"\"{value}\" is not a tool pattern the Copilot CLI run can take");
    }

    return value;
  }
}
