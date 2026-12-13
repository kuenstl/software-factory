using System.Net;
using System.Net.Http.Json;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-008 AC2 and AC5, ADR-sx4c: replacing a token from the health page, and which tokens it lists.</summary>
public sealed class TokenEndpointTests : IDisposable
{
  private readonly RealModeApp _app = new();

  public void Dispose() => _app.Dispose();

  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("first-line\nsecond-line")]
  public async Task PutToken_WhenTheValueIsNotOneLine_ShouldRefuseAndStoreNothing(string value)
  {
    var response = await PutAsync("jira-token", new TokenRequest(value, null));

    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    Assert.DoesNotContain("jira-token", ProtectedSecretStore.Open(_app.DataDirectory).Names());
  }

  [Fact]
  public async Task PutToken_WithoutTheRequestHeader_ShouldRefuse()
  {
    var response = await _app.CreateSignedInClient().PutAsJsonAsync("/api/health/tokens/jira-token", new TokenRequest("value", null));

    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
  }

  [Fact]
  public async Task PutToken_WhenValid_ShouldStoreTheTrimmedValueAndReturnNothing()
  {
    var response = await PutAsync("jira-token", new TokenRequest("  new-jira-value  ", new DateOnly(2027, 8, 31)));

    Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    Assert.Empty(await response.Content.ReadAsStringAsync());
    var store = ProtectedSecretStore.Open(_app.DataDirectory);
    Assert.Equal(("new-jira-value", (DateOnly?)new DateOnly(2027, 8, 31)), (await store.GetSecretAsync("jira-token"), store.ExpiryOf("jira-token")));
  }

  [Fact]
  public async Task PutToken_WithoutADate_ShouldForgetTheDateOfTheReplacedToken()
  {
    await ProtectedSecretStore.Open(_app.DataDirectory).SetSecretAsync("jira-token", "old", new DateOnly(2027, 2, 25));

    await PutAsync("jira-token", new TokenRequest("new", null));

    Assert.Null(ProtectedSecretStore.Open(_app.DataDirectory).ExpiryOf("jira-token"));
  }

  [Fact]
  public async Task GetHealth_WhenAnOptionalTokenIsStored_ShouldListIt()
  {
    await ProtectedSecretStore.Open(_app.DataDirectory).SetSecretAsync("copilot-token", "value");

    var health = await _app.CreateSignedInClient().GetFromJsonAsync<HealthDto>("/api/health", Acceptance.Steps.WebApiSteps.Json);

    var token = Assert.Single(health!.Tokens!, t => t.Secret == "copilot-token");
    Assert.False(token.Required);
  }

  private async Task<HttpResponseMessage> PutAsync(string name, TokenRequest request)
  {
    var client = _app.CreateSignedInClient();
    client.DefaultRequestHeaders.Add(FactoryApi.RequestHeader, "1");
    return await client.PutAsJsonAsync($"/api/health/tokens/{name}", request);
  }
}
