using System.Diagnostics;

namespace Factory.Tests.Support;

/// <summary>Runs git for tests that check patches against the demo repository.</summary>
public static class Git
{
  public static async Task<(int ExitCode, string Output)> RunAsync(string workingDirectory, params string[] args)
  {
    var start = new ProcessStartInfo("git")
    {
      WorkingDirectory = workingDirectory,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
    };
    foreach (var arg in args)
    {
      start.ArgumentList.Add(arg);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started");
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return (process.ExitCode, await stdout + await stderr);
  }

  /// <summary>Copies samples/demo-repo (without build output) into <paramref name="target"/>.</summary>
  public static void CopyDemoRepo(string target)
  {
    var source = RepositoryRoot.Combine("samples", "demo-repo");
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
      var relative = System.IO.Path.GetRelativePath(source, file);
      var parts = relative.Split(System.IO.Path.DirectorySeparatorChar);
      if (parts.Contains("bin") || parts.Contains("obj"))
      {
        continue;
      }

      var destination = System.IO.Path.Combine(target, relative);
      Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination)!);
      File.Copy(file, destination);
    }
  }
}
