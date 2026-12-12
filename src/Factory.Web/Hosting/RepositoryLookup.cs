using System.ComponentModel;
using System.Diagnostics;
using Factory.Core.Secrets;

namespace Factory.Web.Hosting;

/// <summary>What <c>setup reach</c> answers about a repository address (REQ-017 AC5.2, ADR-nqp9).</summary>
/// <param name="Answer"><see cref="RepositoryLookup.Found"/>, <see cref="RepositoryLookup.Missing"/>, <see cref="RepositoryLookup.Unreachable"/> or <see cref="RepositoryLookup.Invalid"/>.</param>
/// <param name="Detail">Why, in words for the wizard; empty when the repository was found.</param>
/// <param name="CloneUrl">The address git was asked; empty for an address that is none.</param>
public sealed record RepositoryLookupResult(string Answer, string Detail, string CloneUrl);

/// <summary>How git answered <c>git ls-remote</c>: its exit code, or <c>null</c> when it did not run or answer in time, and its standard error.</summary>
public sealed record GitAnswer(int? ExitCode, string Error);

/// <summary>
/// Asks git whether a repository answers at the address the first-run wizard was given (REQ-017 AC5.2,
/// ADR-nqp9): <c>git ls-remote &lt;clone address&gt; HEAD</c>, isolated as all of the factory's git
/// (<see cref="GitIsolation"/>: no global configuration and so no credential helper, no prompt). Without
/// a token a private repository looks missing, so <see cref="Missing"/> says "not found, or private".
/// </summary>
public sealed class RepositoryLookup
{
  public const string Found = "found";
  public const string Missing = "missing";
  public const string Unreachable = "unreachable";
  public const string Invalid = "invalid";

  /// <summary>How long git may take before the server counts as not answering.</summary>
  public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

  // What git (over https) writes when the server answers but shows no repository: GitHub's 404 page
  // ("Repository not found"), a 401 or 403 that would need a sign-in, and git giving up on the prompt.
  private static readonly string[] MissingSigns =
  [
    "repository not found", "not found", "authentication failed", "could not read username", "terminal prompts disabled",
    "returned error: 401", "returned error: 403", "returned error: 404",
  ];

  private readonly Func<string, CancellationToken, Task<GitAnswer>> _lsRemote;

  /// <param name="lsRemote">Runs <c>git ls-remote &lt;url&gt; HEAD</c> and returns how git answered.</param>
  public RepositoryLookup(Func<string, CancellationToken, Task<GitAnswer>> lsRemote) => _lsRemote = lsRemote;

  /// <summary>The lookup with this machine's git.</summary>
  public static RepositoryLookup ThisMachine() => new(RunGitAsync);

  /// <summary>Reads <paramref name="address"/> as <see cref="RepositoryUrl.TryParse"/> does and, when it names a repository, asks git.</summary>
  public async Task<RepositoryLookupResult> LookUpAsync(string? address, CancellationToken ct = default)
  {
    if (!RepositoryUrl.TryParse(address, out var repository, out var problem))
    {
      return new RepositoryLookupResult(Invalid, $"repositoryUrl {problem}.", "");
    }

    var clone = repository.CloneUrl;
    var git = await _lsRemote(clone, ct);
    if (git.ExitCode == 0)
    {
      return new RepositoryLookupResult(Found, "", clone);
    }

    if (git.ExitCode is null)
    {
      return new RepositoryLookupResult(Unreachable, git.Error.Trim() is { Length: > 0 } why ? why : "git did not answer.", clone);
    }

    var line = LastLine(git.Error);
    return MissingSigns.Any(sign => git.Error.Contains(sign, StringComparison.OrdinalIgnoreCase))
      ? new RepositoryLookupResult(Missing, $"No repository answered at {clone}: not found, or private.", clone)
      : new RepositoryLookupResult(Unreachable, line.Length > 0 ? line : $"git stopped with exit code {git.ExitCode}.", clone);
  }

  // git's last word, without "fatal: ", e.g. "unable to access '…': Could not resolve host: …".
  private static string LastLine(string error)
  {
    var line = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
    return line.StartsWith("fatal: ", StringComparison.Ordinal) ? line["fatal: ".Length..] : line;
  }

  private static async Task<GitAnswer> RunGitAsync(string cloneUrl, CancellationToken ct)
  {
    var start = GitIsolation.StartInfo(Path.GetTempPath(), ["ls-remote", "--", cloneUrl, "HEAD"]);
    start.RedirectStandardInput = true;
    start.CreateNoWindow = true;
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(Timeout);
    Process? process;
    try
    {
      process = Process.Start(start);
    }
    catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
    {
      return new GitAnswer(null, "git cannot be run on this machine.");
    }

    if (process is null)
    {
      return new GitAnswer(null, "git cannot be run on this machine.");
    }

    using (process)
    {
      process.StandardInput.Close();
      var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
      var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
      try
      {
        await process.WaitForExitAsync(timeout.Token);
      }
      catch (OperationCanceledException)
      {
        process.Kill(entireProcessTree: true);
        return new GitAnswer(null, $"{new Uri(cloneUrl).Host} did not answer within {Timeout.TotalSeconds:0} seconds.");
      }

      await output;
      return new GitAnswer(process.ExitCode, await error);
    }
  }
}
