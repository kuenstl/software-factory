using System.Net;

namespace Factory.Connectors.Http;

/// <summary>
/// Sends a request again when the server answers <c>429 Too Many Requests</c> (REQ-015 AC7).
/// Bitbucket Data Center's rate limiting refuses a request with 429 before handling it, so
/// sending it again, writes included, does it once (docs/api-notes/bitbucket.md). It waits as
/// long as <c>Retry-After</c> says, at most <see cref="MaxWait"/>, or else 1, 2, 4 seconds, and
/// gives up after <see cref="MaxRetries"/> retries with the last 429, which the caller reports
/// as a <c>ConnectorException</c>.
/// </summary>
/// <param name="wait">Waits the given time; <see cref="Task.Delay(TimeSpan, CancellationToken)"/> unless a test replaces it.</param>
public sealed class RateLimitRetryHandler(Func<TimeSpan, CancellationToken, Task>? wait = null) : DelegatingHandler
{
  public const int MaxRetries = 3;

  public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

  private readonly Func<TimeSpan, CancellationToken, Task> _wait = wait ?? Task.Delay;

  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    for (var retry = 0; ; retry++)
    {
      var response = await base.SendAsync(request, cancellationToken);
      if (response.StatusCode != HttpStatusCode.TooManyRequests || retry == MaxRetries)
      {
        return response;
      }

      var delay = DelayOf(response, retry);
      response.Dispose();
      await _wait(delay, cancellationToken);
    }
  }

  /// <summary><c>Retry-After</c> as seconds or a date, capped at <see cref="MaxWait"/>; without it 1, 2, 4 seconds.</summary>
  private static TimeSpan DelayOf(HttpResponseMessage response, int retry)
  {
    var retryAfter = response.Headers.RetryAfter;
    var asked = retryAfter?.Delta ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
    var delay = asked ?? TimeSpan.FromSeconds(1 << retry);
    return delay < TimeSpan.Zero ? TimeSpan.Zero : delay > MaxWait ? MaxWait : delay;
  }
}
