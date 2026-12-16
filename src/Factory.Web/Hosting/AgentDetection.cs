using System.Diagnostics;
using System.Text.Json;

namespace Factory.Web.Hosting;

/// <summary>
/// An agent command-line tool on this machine, as the first-run wizard shows it (REQ-017 AC5.3, ADR-0059).
/// The factory uses the login the tool already holds, so the wizard asks for no token or key.
/// </summary>
/// <param name="Executor"><c>copilot-sdk</c> or <c>claude</c>: the executor that would use it.</param>
/// <param name="Path">Where the tool is; empty when it was not found.</param>
/// <param name="Version">The first line of <c>--version</c>; empty when it did not answer.</param>
/// <param name="SignedIn">Whether the tool says it is signed in; <c>null</c> when it has no way to tell (the Copilot CLI).</param>
public sealed record AgentTool(string Executor, string Name, bool Found, string Path, string Version, bool? SignedIn)
{
  /// <summary>Found and, where it can tell, signed in.</summary>
  public bool Usable => Found && SignedIn != false;
}

/// <summary>
/// Finds the Copilot CLI and the Claude CLI that are installed for this user and asks the Claude CLI
/// whether it is signed in. It starts only these two tools, with fixed arguments, and reads nothing from
/// their configuration or login files.
/// </summary>
/// <remarks>
/// UNVERIFIED: the Copilot CLI has no documented sign-in check, so <see cref="AgentTool.SignedIn"/> stays
/// <c>null</c> for it; a run without a login fails with the CLI's own message.
/// </remarks>
public sealed class AgentDetection
{
  public const string CopilotCommand = "copilot";
  public const string ClaudeCommand = "claude";

  private readonly Func<string, string?> _find;
  private readonly Func<string, IReadOnlyList<string>, string?> _run;

  /// <param name="find">The path of a command on the PATH, or <c>null</c>.</param>
  /// <param name="run">The standard output of a command, or <c>null</c> when it failed or timed out.</param>
  public AgentDetection(Func<string, string?> find, Func<string, IReadOnlyList<string>, string?> run)
  {
    _find = find;
    _run = run;
  }

  /// <summary>The detection on this machine.</summary>
  public static AgentDetection ThisMachine() => new(FindOnPath, RunWithTimeout);

  /// <param name="copilotPath">A path the person chose, or <c>null</c> to search the PATH.</param>
  /// <param name="claudePath">A path the person chose, or <c>null</c> to search the PATH.</param>
  /// <remarks>
  /// The two tools are asked side by side: each may take seconds to answer (REQ-017 AC5.3). The questions to
  /// one tool are asked one after the other, because each start of the Claude CLI may write its
  /// <c>~/.claude.json</c>, which on Windows fails while another start holds it (EBUSY).
  /// </remarks>
  public IReadOnlyList<AgentTool> Detect(string? copilotPath = null, string? claudePath = null)
  {
    var copilot = Task.Run(() => Copilot(copilotPath));
    var claude = Task.Run(() => Claude(claudePath));
    return [copilot.GetAwaiter().GetResult(), claude.GetAwaiter().GetResult()];
  }

  private AgentTool Copilot(string? configured)
  {
    var path = Locate(CopilotCommand, configured);
    return path is null
      ? new AgentTool(RealModeReadiness.CopilotExecutor, "Copilot CLI", false, "", "", null)
      : new AgentTool(RealModeReadiness.CopilotExecutor, "Copilot CLI", true, path, FirstLine(_run(path, ["--version"])), null);
  }

  private AgentTool Claude(string? configured)
  {
    var path = Locate(ClaudeCommand, configured);
    if (path is null)
    {
      return new AgentTool(RealModeReadiness.ClaudeExecutor, "Claude CLI", false, "", "", null);
    }

    var version = FirstLine(_run(path, ["--version"]));
    var signedIn = SignedIn(_run(path, ["auth", "status"]));
    return new AgentTool(RealModeReadiness.ClaudeExecutor, "Claude CLI", true, path, version, signedIn);
  }

  private string? Locate(string command, string? configured) =>
    string.IsNullOrWhiteSpace(configured) ? _find(command) : File.Exists(configured) ? configured : null;

  /// <summary><c>claude auth status</c> prints JSON with <c>loggedIn</c> (Claude Code 2.1, checked by hand).</summary>
  private static bool SignedIn(string? output)
  {
    try
    {
      using var json = JsonDocument.Parse(output ?? "");
      return json.RootElement.TryGetProperty("loggedIn", out var value) && value.ValueKind == JsonValueKind.True;
    }
    catch (JsonException)
    {
      return false;
    }
  }

  private static string FirstLine(string? text) =>
    (text ?? "").Split('\n', 2)[0].Trim();

  private static string? FindOnPath(string command)
  {
    var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat" } : [""];
    foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
    {
      foreach (var extension in extensions)
      {
        var candidate = System.IO.Path.Combine(directory.Trim('"'), command + extension);
        if (File.Exists(candidate))
        {
          return candidate;
        }
      }
    }

    return null;
  }

  private static string? RunWithTimeout(string file, IReadOnlyList<string> arguments)
  {
    var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true };
    foreach (var argument in arguments)
    {
      start.ArgumentList.Add(argument);
    }

    try
    {
      using var process = Process.Start(start);
      if (process is null)
      {
        return null;
      }

      process.StandardInput.Close();
      var output = process.StandardOutput.ReadToEndAsync();
      process.StandardError.ReadToEndAsync().ContinueWith(_ => { }, TaskScheduler.Default);
      if (!process.WaitForExit(TimeSpan.FromSeconds(15)))
      {
        process.Kill(entireProcessTree: true);
        return null;
      }

      return process.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
    }
    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
    {
      return null;
    }
  }
}
