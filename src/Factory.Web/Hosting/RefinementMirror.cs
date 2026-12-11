using Factory.Core;
using Factory.Core.Ports;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// The source mirror as the refinement agent reads it (REQ-002 AC24). Before a turn it refreshes the
/// mirror unless a refresh was tried within <see cref="FreshFor"/>; a refresh that fails while a mirror
/// exists leaves that mirror as it is, so the chat does not depend on the source control server. The
/// turn then holds the working tree, so no refresh changes it while the agent reads.
/// </summary>
public sealed class RefinementMirror(
  ISourceMirror mirror,
  SourceMirrorFolder folder,
  IOptions<FactoryOptions> options,
  TimeProvider time,
  ILogger<RefinementMirror> logger)
{
  /// <summary>How long a refresh serves the following turns.</summary>
  public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(30);

  private readonly SemaphoreSlim _gate = new(1, 1);
  private DateTimeOffset? _triedAt;

  /// <summary>Refreshes the mirror if due, then holds it until the returned hold is disposed.</summary>
  public async Task<IAsyncDisposable> ReadAsync(CancellationToken ct = default)
  {
    await RefreshIfDueAsync(ct);
    return await mirror.HoldAsync(ct);
  }

  private async Task RefreshIfDueAsync(CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try
    {
      var now = time.GetUtcNow();
      if (_triedAt is { } triedAt && now - triedAt < FreshFor)
      {
        return;
      }

      try
      {
        await mirror.RefreshAsync(options.Value.BaseBranch, ct);
      }
      catch (Exception e) when (e is not OperationCanceledException && Directory.Exists(Path.Combine(folder.Path, ".git")))
      {
        logger.LogWarning(e, "The source mirror could not be refreshed; the refinement agent reads it as it is");
      }

      _triedAt = now;
    }
    finally
    {
      _gate.Release();
    }
  }
}
