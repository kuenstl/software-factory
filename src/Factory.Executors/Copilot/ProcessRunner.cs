using System.Diagnostics;
using System.Text;

namespace Factory.Executors.Copilot;

/// <summary>Runs a program without a shell and captures its output.</summary>
internal static class ProcessRunner
{
  /// <param name="Output">Standard output and standard error, as they came.</param>
  /// <param name="StandardOutput">Standard output alone, e.g. a diff without git's warnings.</param>
  public sealed record Result(int ExitCode, string Output, bool TimedOut, string StandardOutput = "");

  public static async Task<Result> RunAsync(string workingDirectory, string program, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct)
  {
    var start = new ProcessStartInfo(program)
    {
      WorkingDirectory = workingDirectory,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
    };
    foreach (var arg in args)
    {
      start.ArgumentList.Add(arg);
    }

    start.Environment["GIT_TERMINAL_PROMPT"] = "0";
    start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"{program} could not be started");
    var output = new StringBuilder();
    var standardOutput = new StringBuilder();
    var stdout = PumpAsync(process.StandardOutput, output, standardOutput);
    var stderr = PumpAsync(process.StandardError, output, null);
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    limit.CancelAfter(timeout);
    try
    {
      await process.WaitForExitAsync(limit.Token);
    }
    catch (OperationCanceledException)
    {
      process.Kill(entireProcessTree: true);
      await process.WaitForExitAsync(CancellationToken.None);
      await Task.WhenAll(stdout, stderr);
      ct.ThrowIfCancellationRequested();
      return new Result(-1, output.ToString(), TimedOut: true, standardOutput.ToString());
    }

    await Task.WhenAll(stdout, stderr);
    return new Result(process.ExitCode, output.ToString(), TimedOut: false, standardOutput.ToString());
  }

  public static async Task<string> GitAsync(string workingDirectory, CancellationToken ct, params string[] args)
  {
    var result = await RunAsync(workingDirectory, "git", args, TimeSpan.FromMinutes(5), ct);
    return result.ExitCode == 0
      ? result.Output
      : throw new InvalidOperationException($"git {args[0]} failed: {result.Output.Trim()}");
  }

  /// <summary>Runs git and returns its standard output only; throws with both outputs when git fails.</summary>
  /// <remarks>For output that becomes data, e.g. a patch: a warning on standard error must not end up in it.</remarks>
  public static async Task<string> GitOutputAsync(string workingDirectory, CancellationToken ct, params string[] args)
  {
    var result = await RunAsync(workingDirectory, "git", args, TimeSpan.FromMinutes(5), ct);
    return result.ExitCode == 0
      ? result.StandardOutput
      : throw new InvalidOperationException($"git {args[0]} failed: {result.Output.Trim()}");
  }

  private static async Task PumpAsync(StreamReader reader, StringBuilder into, StringBuilder? alsoInto)
  {
    var buffer = new char[4096];
    int read;
    while ((read = await reader.ReadAsync(buffer)) > 0)
    {
      lock (into)
      {
        into.Append(buffer, 0, read);
      }

      alsoInto?.Append(buffer, 0, read);
    }
  }
}
