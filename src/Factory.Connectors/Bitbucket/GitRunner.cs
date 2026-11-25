using System.Diagnostics;

namespace Factory.Connectors.Bitbucket;

/// <summary>
/// Runs <c>git</c> in one folder with the Bitbucket token, if any, as
/// <c>http.extraHeader</c> in <c>GIT_CONFIG_*</c> environment variables, so it
/// never appears in an argument list. Error output has the token masked. Every call
/// runs no hooks or fsmonitor and ignores replace refs, so git runs nothing the
/// fetched repository or patch names (ADR-0017 decision 2).
/// Shared by <see cref="GitCliPusher"/> and <see cref="BitbucketSourceMirror"/>.
/// </summary>
internal sealed class GitRunner(string folder, string? token)
{
  public async Task<string> RunAsync(CancellationToken ct, params string[] args) =>
    await TryAsync(ct, args) is { } error
      ? throw new InvalidOperationException($"git {args[0]} failed: {error}")
      : _lastOutput;

  private static readonly string[] Safe =
    ["-c", "core.hooksPath=" + (OperatingSystem.IsWindows() ? "NUL" : "/dev/null"), "-c", "core.fsmonitor=false", "--no-replace-objects"];

  private string _lastOutput = "";
  private string _lastRawError = "";

  /// <summary>Whether the last failed command's unmasked output contains <paramref name="text"/>.</summary>
  public bool LastErrorContains(string text) => _lastRawError.Contains(text, StringComparison.Ordinal);

  /// <returns><c>null</c> on success, otherwise git's error output (token masked).</returns>
  public async Task<string?> TryAsync(CancellationToken ct, params string[] args)
  {
    var start = new ProcessStartInfo("git")
    {
      WorkingDirectory = folder,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
    };
    foreach (var arg in Safe.Concat(args))
    {
      start.ArgumentList.Add(arg);
    }

    start.Environment["GIT_TERMINAL_PROMPT"] = "0";
    if (!string.IsNullOrEmpty(token))
    {
      start.Environment["GIT_CONFIG_COUNT"] = "1";
      start.Environment["GIT_CONFIG_KEY_0"] = "http.extraHeader";
      start.Environment["GIT_CONFIG_VALUE_0"] = "Authorization: Bearer " + token;
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started; is it installed on the orchestrator?");
    var stdout = process.StandardOutput.ReadToEndAsync(ct);
    var stderr = process.StandardError.ReadToEndAsync(ct);
    await process.WaitForExitAsync(ct);
    _lastOutput = await stdout;
    _lastRawError = (await stderr + _lastOutput).Trim();
    return process.ExitCode == 0 ? null : Mask(_lastRawError);
  }

  private string Mask(string text) => string.IsNullOrEmpty(token) ? text : text.Replace(token, "***", StringComparison.Ordinal);
}
