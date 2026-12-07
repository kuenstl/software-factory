using System.Diagnostics;

namespace Factory.Connectors.Bitbucket;

/// <summary>
/// Runs git for the orchestrator. The token goes in an <c>http.extraHeader</c> passed through the
/// environment (<c>GIT_CONFIG_COUNT</c>), never on the command line or in a config file, and is
/// masked in every error.
/// </summary>
internal sealed class GitRunner(string folder, string? token, GitAuth? auth = null)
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
    var start = new ProcessStartInfo("git")
    {
      WorkingDirectory = folder,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
    };
    foreach (var arg in args)
    {
      start.ArgumentList.Add(arg);
    }

    start.Environment["GIT_TERMINAL_PROMPT"] = "0";
    if (!string.IsNullOrEmpty(token))
    {
      start.Environment["GIT_CONFIG_COUNT"] = "1";
      start.Environment["GIT_CONFIG_KEY_0"] = "http.extraHeader";
      start.Environment["GIT_CONFIG_VALUE_0"] = (auth ?? GitAuth.Bearer).Header(token);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started; is it installed on the orchestrator?");
    var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
    var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
    try
    {
      await process.WaitForExitAsync(ct);
    }
    catch (OperationCanceledException)
    {
      // Stop git (and what it started) before anyone else touches the repository.
      try
      {
        process.Kill(entireProcessTree: true);
      }
      catch (InvalidOperationException)
      {
        // already exited
      }

      await process.WaitForExitAsync(CancellationToken.None);
      throw;
    }

    _lastOutput = await stdout;
    _lastRawError = (await stderr + _lastOutput).Trim();
    return process.ExitCode == 0 ? null : Mask(_lastRawError);
  }

  private string Mask(string text) => string.IsNullOrEmpty(token)
    ? text
    : text.Replace(token, "***", StringComparison.Ordinal).Replace((auth ?? GitAuth.Bearer).Header(token), "Authorization: ***", StringComparison.Ordinal);
}

/// <summary>
/// How a token authenticates git over HTTPS: Bitbucket documents a bearer header for HTTP access
/// tokens; GitHub documents the token as the HTTP password (<c>x-access-token</c> as user for app
/// installation tokens; docs/api-notes.md).
/// </summary>
/// <param name="BasicUser"><c>null</c>: <c>Authorization: Bearer</c>; else HTTP Basic with this user and the token as password.</param>
public sealed record GitAuth(string? BasicUser)
{
  public static readonly GitAuth Bearer = new((string?)null);

  public string Header(string token) => BasicUser is null
    ? "Authorization: Bearer " + token
    : "Authorization: Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(BasicUser + ":" + token));
}
