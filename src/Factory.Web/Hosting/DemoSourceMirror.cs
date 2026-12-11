using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;

namespace Factory.Web.Hosting;

/// <summary>
/// Demo mode's source repository (ADR-0010): a git copy of the configured
/// folder (samples/demo-repo) under the data directory, created once.
/// Outside demo mode the <see cref="Factory.Connectors.Git.GitSourceMirror"/> fetches it from Bitbucket or GitHub (REQ-021).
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
        // Built beside the mirror and moved into place when complete, so a cancelled or failed
        // build (e.g. a refinement request the user left, REQ-002 AC24) leaves no half-made mirror.
        var building = mirror + ".building";
        NightRunner.DeleteQuietly(building);
        Copy(folder, building);
        await Git(building, ct, "init", "--quiet", "--initial-branch", branch);
        await Git(building, ct, "add", "-A");
        await Git(building, ct, "-c", "user.name=Software Factory", "-c", "user.email=software-factory@localhost", "commit", "--quiet", "-m", "Demo repository");
        NightRunner.DeleteQuietly(mirror); // a folder without .git, left by an older version
        Directory.Move(building, mirror);
      }

      return new SourceSnapshot(mirror, (await Git(mirror, ct, "rev-parse", "HEAD")).Trim());
    }
    finally
    {
      _gate.Release();
    }
  }

  /// <summary>The demo mirror never changes once made, so a hold has nothing to wait for.</summary>
  public Task<IAsyncDisposable> HoldAsync(CancellationToken ct = default) => Task.FromResult<IAsyncDisposable>(NoHold.Instance);

  private sealed class NoHold : IAsyncDisposable
  {
    public static readonly NoHold Instance = new();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
  }

  private static async Task<string> Git(string dir, CancellationToken ct, params string[] args)
  {
    // Isolated (ADR-0018): agent code running as this account may have written ~/.gitconfig.
    var start = GitIsolation.StartInfo(dir, args, scrubSecrets: true);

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
