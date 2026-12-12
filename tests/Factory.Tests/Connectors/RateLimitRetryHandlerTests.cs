using System.Net;
using System.Net.Http.Headers;
using Factory.Connectors.Http;

namespace Factory.Tests.Connectors;

/// <summary>REQ-015 AC7: a request refused with 429 is sent again after a bounded wait.</summary>
public class RateLimitRetryHandlerTests
{
  private readonly List<TimeSpan> _waits = [];
  private readonly Answers _answers = new();
  private readonly HttpClient _client;

  public RateLimitRetryHandlerTests()
  {
    var handler = new RateLimitRetryHandler((delay, _) =>
    {
      _waits.Add(delay);
      return Task.CompletedTask;
    })
    { InnerHandler = _answers };
    _client = new HttpClient(handler) { BaseAddress = new Uri("https://bitbucket.example.test/") };
  }

  [Fact]
  public async Task SendAsync_WhenRateLimitedOnce_ShouldSendTheSameRequestAgainAndReturnTheAnswer()
  {
    _answers.Add(HttpStatusCode.TooManyRequests).Add(HttpStatusCode.Created);

    using var response = await _client.PostAsync("rest/api/latest/x", new StringContent("""{"text":"hi"}"""));

    Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    Assert.Equal(["""{"text":"hi"}""", """{"text":"hi"}"""], _answers.Bodies);
    Assert.Equal([TimeSpan.FromSeconds(1)], _waits);
  }

  [Fact]
  public async Task SendAsync_WhenRateLimitedWithoutRetryAfter_ShouldWaitOneTwoFourSecondsThenReturnThe429()
  {
    for (var i = 0; i <= RateLimitRetryHandler.MaxRetries; i++)
    {
      _answers.Add(HttpStatusCode.TooManyRequests);
    }

    using var response = await _client.GetAsync("rest/api/latest/x");

    Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], _waits);
    Assert.Equal(RateLimitRetryHandler.MaxRetries + 1, _answers.Bodies.Count);
  }

  [Fact]
  public async Task SendAsync_WhenRetryAfterIsGiven_ShouldWaitThatLongButNoLongerThanTheCap()
  {
    _answers.Add(HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(3))
      .Add(HttpStatusCode.TooManyRequests, TimeSpan.FromMinutes(10))
      .Add(HttpStatusCode.OK);

    using var response = await _client.GetAsync("rest/api/latest/x");

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal([TimeSpan.FromSeconds(3), RateLimitRetryHandler.MaxWait], _waits);
  }

  [Fact]
  public async Task SendAsync_WhenTheServerAnswersAnotherError_ShouldNotRetry()
  {
    _answers.Add(HttpStatusCode.ServiceUnavailable);

    using var response = await _client.GetAsync("rest/api/latest/x");

    Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    Assert.Empty(_waits);
  }

  /// <summary>Answers requests in order with the given status codes and records each request's body.</summary>
  private sealed class Answers : HttpMessageHandler
  {
    private readonly Queue<(HttpStatusCode Status, TimeSpan? RetryAfter)> _queue = new();

    public List<string> Bodies { get; } = [];

    public Answers Add(HttpStatusCode status, TimeSpan? retryAfter = null)
    {
      _queue.Enqueue((status, retryAfter));
      return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
      var (status, retryAfter) = _queue.Dequeue();
      var response = new HttpResponseMessage(status);
      if (retryAfter is { } delta)
      {
        response.Headers.RetryAfter = new RetryConditionHeaderValue(delta);
      }

      return response;
    }
  }
}
