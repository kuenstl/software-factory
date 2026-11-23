using System.Diagnostics;

namespace Factory.Tests.Support;

/// <summary>Runs a program with extra environment variables, for tests of shell scripts.</summary>
public static class ProcessRun
{
  public static async Task<(int ExitCode, string Output)> RunAsync(string workingDirectory, string program, IEnumerable<string> args, IReadOnlyDictionary<string, string> environment)
  {
    var start = new ProcessStartInfo(program) { WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var arg in args)
    {
      start.ArgumentList.Add(arg);
    }

    foreach (var (name, value) in environment)
    {
      start.Environment[name] = value;
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException($"{program} could not be started");
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return (process.ExitCode, await stdout + await stderr);
  }
}
