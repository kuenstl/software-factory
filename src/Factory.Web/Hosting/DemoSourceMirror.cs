using Factory.Core.Ports;
using Factory.Executors.Copilot;

namespace Factory.Web.Hosting;

/// <summary>
/// Demo mode's source repository (ADR-0010): a git copy of the configured
/// folder (samples/demo-repo) under the data directory, created once.
/// Production keeps a mirror of Bitbucket instead (not built yet).
/// </summary>
public sealed class DemoSourceMirror(string folder, string mirror) : ISourceMirror
{
  private readonly SemaphoreSlim _gate = new(1, 1);

  public async Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
  {
    await _gate.WaitAsync(ct);
    try
    {
      if (!Directory.Exists(Path.Combine(mirror, ".git")))
      {
        Copy(folder, mirror);
        await Git(mirror, ct, "init", "--quiet", "--initial-branch", branch);
        await Git(mirror, ct, "add", "-A");
        await Git(mirror, ct, "-c", "user.name=Software Factory", "-c", "user.email=software-factory@localhost", "commit", "--quiet", "-m", "Demo repository");
      }

      return new SourceSnapshot(mirror, (await Git(mirror, ct, "rev-parse", "HEAD")).Trim());
    }
    finally
    {
      _gate.Release();
    }
  }

  public async Task<SourceSnapshot?> PeekAsync(CancellationToken ct = default) =>
    Directory.Exists(Path.Combine(mirror, ".git")) ? new SourceSnapshot(mirror, (await Git(mirror, ct, "rev-parse", "HEAD")).Trim()) : null;

  private static async Task<string> Git(string dir, CancellationToken ct, params string[] args)
  {
    var start = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var arg in args)
    {
      start.ArgumentList.Add(arg);
    }

    using var process = System.Diagnostics.Process.Start(start)!;
    var output = process.StandardOutput.ReadToEndAsync(ct);
    var error = process.StandardError.ReadToEndAsync(ct);
    await process.WaitForExitAsync(ct);
    return process.ExitCode == 0 ? await output : throw new InvalidOperationException($"git {args[0]} failed: {await error}");
  }

  private static void Copy(string from, string to)
  {
    foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
    {
      var relative = Path.GetRelativePath(from, file);
      if (relative.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or ".git"))
      {
        continue;
      }

      Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(to, relative))!);
      File.Copy(file, Path.Combine(to, relative));
    }
  }
}
