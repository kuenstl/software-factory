using System.Diagnostics;
using Factory.Core.Secrets;

namespace Factory.Connectors.Git;

/// <summary>
/// Runs <c>git</c> in one folder with the source control token, if any, as
/// <c>http.&lt;remote&gt;.extraHeader</c> in <c>GIT_CONFIG_*</c> environment variables, so it
/// never appears in an argument list and is sent to the remote only. Error output has the
/// token masked. Git runs isolated (<see cref="GitIsolation"/>, ADR-0018): no global or system
/// configuration, no hooks, no fsmonitor, no replace refs, no redirects, so git runs nothing
/// the fetched repository or patch names and code that wrote the account's <c>~/.gitconfig</c>
/// never sees the token. Shared by <see cref="GitCliPusher"/> and <see cref="GitSourceMirror"/>.
/// </summary>
internal sealed class GitRunner(string folder, string remoteUrl, string? token, GitConnectorOptions options)
{
  public async Task<string> RunAsync(CancellationToken ct, params string[] args) =>
    await TryAsync(ct, args) is { } error
      ? throw new InvalidOperationException($"git {args[0]} failed: {error}")
      : _lastOutput;

  private string _lastOutput = "";
  private string _lastRawError = "";

  /// <summary>Whether the last failed command's unmasked output contains <paramref name="text"/>.</summary>
  public bool LastErrorContains(string text) => _lastRawError.Contains(text, StringComparison.Ordinal);

  /// <returns><c>null</c> on success, otherwise git's error output (token masked).</returns>
  public async Task<string?> TryAsync(CancellationToken ct, params string[] args)
  {
    // Redirects are not followed: the header must not reach another host. The host's own settings come last and win.
    string[] settings = ["-c", "http.followRedirects=false", "-c", "protocol.allow=never", "-c", "protocol.https.allow=always", "-c", "protocol.file.allow=always",
      .. options.GitConfig.SelectMany(s => new[] { "-c", $"{s.Key}={s.Value}" })];
    var start = GitIsolation.StartInfo(folder, [.. settings, .. args], scrubSecrets: true);
    if (!string.IsNullOrEmpty(token))
    {
      start.Environment["GIT_CONFIG_COUNT"] = "1";
      start.Environment["GIT_CONFIG_KEY_0"] = $"http.{remoteUrl}.extraHeader";
      start.Environment["GIT_CONFIG_VALUE_0"] = "Authorization: " + options.GitAuthorization(token);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started; is it installed on the orchestrator?");
    var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
    var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    limit.CancelAfter(options.GitTimeout);
    try
    {
      await process.WaitForExitAsync(limit.Token);
    }
    catch (OperationCanceledException)
    {
      process.Kill(entireProcessTree: true);
      await process.WaitForExitAsync(CancellationToken.None);
      ct.ThrowIfCancellationRequested();
      _lastRawError = $"git {args[0]} did not finish within {options.GitTimeout}";
      return _lastRawError;
    }

    _lastOutput = await stdout;
    _lastRawError = (await stderr + _lastOutput).Trim();
    return process.ExitCode == 0 ? null : Mask(_lastRawError);
  }

  private string Mask(string text) => string.IsNullOrEmpty(token) ? text : text.Replace(token, "***", StringComparison.Ordinal);
}
