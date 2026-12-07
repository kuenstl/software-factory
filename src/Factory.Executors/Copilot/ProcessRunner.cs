using System.Diagnostics;
using System.Text;
using Factory.Core.Secrets;

namespace Factory.Executors.Copilot;

/// <summary>
/// Runs a program without a shell and captures its output. Every program it starts may run code
/// an agent wrote (tests, git with a configuration the agent touched), so the orchestrator's
/// secrets are removed from its environment (<see cref="ChildEnvironment"/>, QUAL-001), and git
/// reads no global or system configuration (<see cref="GitIsolation"/>, ADR-0018).
/// </summary>
internal static class ProcessRunner
{
  /// <param name="Output">Standard output and standard error together, as a person reads them.</param>
  /// <param name="StandardOutput">Standard output alone, e.g. the patch <c>git diff</c> writes.</param>
  public sealed record Result(int ExitCode, string Output, string StandardOutput, bool TimedOut);

  public static Task<Result> RunAsync(string workingDirectory, string program, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct)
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

    ChildEnvironment.Scrub(start.Environment);
    start.Environment["GIT_TERMINAL_PROMPT"] = "0";
    start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
    return RunAsync(start, timeout, ct);
  }

  /// <summary>Git with <see cref="GitIsolation"/>; <c>--no-ext-diff --no-textconv</c> are the caller's for diffs.</summary>
  public static Task<Result> RunGitAsync(string workingDirectory, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct) =>
    RunAsync(GitIsolation.StartInfo(workingDirectory, args), timeout, ct);

  /// <returns>Git's standard output.</returns>
  /// <exception cref="InvalidOperationException">Git failed; the message holds its output.</exception>
  public static async Task<string> GitAsync(string workingDirectory, CancellationToken ct, params string[] args)
  {
    var result = await RunGitAsync(workingDirectory, args, TimeSpan.FromMinutes(5), ct);
    return result.ExitCode == 0
      ? result.StandardOutput
      : throw new InvalidOperationException($"git {args[0]} failed: {result.Output.Trim()}");
  }

  private static async Task<Result> RunAsync(ProcessStartInfo start, TimeSpan timeout, CancellationToken ct)
  {
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} could not be started");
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
      return new Result(-1, output.ToString(), standardOutput.ToString(), TimedOut: true);
    }

    await Task.WhenAll(stdout, stderr);
    return new Result(process.ExitCode, output.ToString(), standardOutput.ToString(), TimedOut: false);
  }

  private static async Task PumpAsync(StreamReader reader, StringBuilder combined, StringBuilder? alone)
  {
    var buffer = new char[4096];
    int read;
    while ((read = await reader.ReadAsync(buffer)) > 0)
    {
      lock (combined)
      {
        combined.Append(buffer, 0, read);
      }

      alone?.Append(buffer, 0, read);
    }
  }
}
