using System.ComponentModel;
using System.Diagnostics;
using Factory.Core.Secrets;

namespace Factory.Connectors.GitHub;

/// <summary>
/// The orchestrator's GitHub token from the GitHub CLI's sign-in (REQ-039 AC8, ADR-0054): <c>gh auth token
/// --hostname &lt;host&gt;</c>, so nobody has to create and store a token. When <c>gh</c> is not installed or
/// not signed in, the stored secret of the same name is used. Answers only the GitHub token secret (<c>github-token</c>);
/// every other name goes to <paramref name="inner"/>. The token is kept in memory for <see cref="CacheFor"/>,
/// never logged and never in an exception message. Like every token, it stays in the orchestrator (QUAL-001).
/// </summary>
public sealed class GhCliSecretProvider(ISecretProvider inner, GitHubOptions options, TimeProvider time) : ISecretProvider
{
  /// <summary>How long a token from <c>gh</c> is reused before <c>gh</c> is asked again.</summary>
  public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);

  /// <summary>How long <c>gh</c> may take to answer.</summary>
  public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

  private readonly SemaphoreSlim _gate = new(1, 1);
  private string? _token;
  private DateTimeOffset _fetchedAt;

  /// <summary>Where the last GitHub token came from: <c>gh</c>, <c>stored github-token</c>, or <c>null</c> before the first.</summary>
  public string? LastSource { get; private set; }

  public async Task<string> GetSecretAsync(string name, CancellationToken ct = default)
  {
    if (name != options.TokenSecret)
    {
      return await inner.GetSecretAsync(name, ct);
    }

    await _gate.WaitAsync(ct);
    try
    {
      if (_token is not null && time.GetUtcNow() - _fetchedAt < CacheFor)
      {
        return _token;
      }

      if (await AskGhAsync(ct) is { } token)
      {
        (_token, _fetchedAt, LastSource) = (token, time.GetUtcNow(), "gh");
        return token;
      }
    }
    finally
    {
      _gate.Release();
    }

    try
    {
      var stored = await inner.GetSecretAsync(name, ct);
      LastSource = $"stored {name}";
      return stored;
    }
    catch (SecretNotFoundException)
    {
      throw new SecretNotFoundException(name, $"the GitHub CLI has no sign-in for {Host}; run `gh auth login`, or store a token as '{name}'");
    }
  }

  private string Host => options.GitUri().Host;

  /// <returns>The token, or <c>null</c> when <c>gh</c> is missing, fails or says nothing.</returns>
  private async Task<string?> AskGhAsync(CancellationToken ct)
  {
    var start = new ProcessStartInfo(options.GhPath)
    {
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      RedirectStandardInput = true,
      UseShellExecute = false,
      CreateNoWindow = true,
    };
    foreach (var arg in (string[])["auth", "token", "--hostname", Host])
    {
      start.ArgumentList.Add(arg);
    }

    if (!string.IsNullOrWhiteSpace(options.GhUser))
    {
      start.ArgumentList.Add("--user");
      start.ArgumentList.Add(options.GhUser);
    }

    // gh must not ask anything: there is nobody at the terminal.
    start.Environment["GH_PROMPT_DISABLED"] = "1";
    start.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";

    Process? process;
    try
    {
      process = Process.Start(start);
    }
    catch (Win32Exception)
    {
      return null; // gh is not installed
    }

    if (process is null)
    {
      return null;
    }

    using (process)
    {
      process.StandardInput.Close();
      var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
      var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
      using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
      limit.CancelAfter(Timeout);
      try
      {
        await process.WaitForExitAsync(limit.Token);
      }
      catch (OperationCanceledException)
      {
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        return null;
      }

      await stderr;
      var token = (await stdout).Trim();
      return process.ExitCode == 0 && token.Length > 0 && !token.Any(char.IsWhiteSpace) ? token : null;
    }
  }
}
