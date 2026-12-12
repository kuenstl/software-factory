using System.Diagnostics;
using Factory.Core;
using Factory.Core.Health;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Runs every registered <see cref="ConnectionCheck"/> at once for the health page (REQ-008 AC1). Each
/// check gets <see cref="FactoryOptions.ConnectionCheckTimeout"/>; one that fails or does not answer
/// does not hold up the others. Nothing is written anywhere: the checks only read.
/// </summary>
public sealed class ConnectionChecks(IEnumerable<ConnectionCheck> checks, IOptions<FactoryOptions> options, TimeProvider time)
{
  /// <summary>The results in the order the checks were registered.</summary>
  public async Task<IReadOnlyList<ConnectionResult>> RunAsync(CancellationToken ct = default) =>
    await Task.WhenAll(checks.Select(c => RunAsync(c, ct)));

  private async Task<ConnectionResult> RunAsync(ConnectionCheck check, CancellationToken ct)
  {
    var timeout = options.Value.ConnectionCheckTimeout;
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    limit.CancelAfter(timeout);
    var started = time.GetTimestamp();
    long Took() => (long)time.GetElapsedTime(started).TotalMilliseconds;
    try
    {
      // The probe may block (an agent tool's --version); it must not hold up the other checks.
      var detail = await Task.Run(() => check.Probe(limit.Token), limit.Token);
      return new ConnectionResult(check.System, true, detail, Took());
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      return new ConnectionResult(check.System, false, $"{check.System} did not answer within {timeout.TotalSeconds:0.##} s", Took());
    }
    catch (Exception e) when (!ct.IsCancellationRequested && ExternalProblem.Is(e))
    {
      return new ConnectionResult(check.System, false, e.Message, Took());
    }
  }
}
