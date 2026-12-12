using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Factory.Core.Domain;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of WebApi.feature (REQ-019): the same flows as the pages, as JSON.</summary>
[Binding]
public sealed class WebApiSteps(DemoContext demo)
{
  /// <summary>How the API writes JSON: camelCase, enums by name.</summary>
  public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

  private RefinementDto? _refinement;

  [When("the client reads {word}")]
  public async Task WhenTheClientReads(string path) => demo.Response = await Client().GetAsync(path);

  [When("another machine reads {word}")]
  public async Task WhenAnotherMachineReads(string path)
  {
    var context = await demo.RequireApp().Server.SendAsync(c =>
    {
      c.Request.Method = "GET";
      c.Request.Path = path;
      c.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
    });
    demo.Response = new HttpResponseMessage((HttpStatusCode)context.Response.StatusCode);
  }

  [Then(@"^the response lists ""Refine"" for (.+) in stage I$")]
  public async Task ThenTheResponseListsRefine(string keys)
  {
    var expected = keys.Replace(" and ", ", ", StringComparison.Ordinal).Split(", ");
    var overview = await ReadAsync<OverviewDto>();
    var subjects = overview.Items.Where(i => i.Kind == AttentionKind.Refine && i.StageNumeral == "I" && i.Action == "Refine").Select(i => i.Subject);
    Assert.Equal(expected, subjects);
  }

  [Then("stage I has {int} open items")]
  public async Task ThenStageIHas(int count) =>
    Assert.Equal(count, (await ReadAsync<OverviewDto>()).Stages.Single(s => s.Numeral == "I").Count);

  [When(@"^the client starts refining (ACME-\d+) through the API$")]
  public async Task WhenTheClientStartsRefining(string key) =>
    _refinement = await WriteAsync<RefinementDto>(HttpMethod.Post, $"/api/refinements/{key}/start", null);

  [When("the client accepts every proposal through the API until the draft is ready")]
  public async Task WhenTheClientAcceptsEveryProposal()
  {
    while (_refinement!.Step != RefinementStep.Done)
    {
      var reply = await WriteAsync<ReplyResponse>(HttpMethod.Post, $"/api/refinements/{_refinement.Id}/reply", new ReplyRequest(_refinement.Suggestion));
      Assert.True(reply.Accepted, reply.Problem);
      _refinement = reply.Refinement;
    }
  }

  [When("the client checks the draft against today's code through the API")]
  public async Task WhenTheClientChecksTheDraft() =>
    _refinement = await WriteAsync<RefinementDto>(HttpMethod.Post, $"/api/refinements/{_refinement!.Id}/scenario-check", null);

  [When("the client approves the draft through the API")]
  public async Task WhenTheClientApproves() =>
    _refinement = await WriteAsync<RefinementDto>(HttpMethod.Post, $"/api/refinements/{_refinement!.Id}/approve", null);

  [Then(@"^the refinement of (ACME-\d+) is ""(\w+)"" by ""(.+)""$")]
  public async Task ThenTheRefinementIs(string key, string state, string user)
  {
    var view = await Client().GetFromJsonAsync<RefinementViewDto>($"/api/refinements/{key}", Json);
    Assert.Equal((Enum.Parse<RefinementState>(state), user), (view!.Refinement!.State, view.Refinement.ApprovedBy));
  }

  [When(@"^the client starts refining (ACME-\d+) without the request header$")]
  public async Task WhenTheClientStartsWithoutTheHeader(string key) =>
    demo.Response = await Client().PostAsync($"/api/refinements/{key}/start", null);

  [Then("the response status is {int}")]
  public void ThenTheResponseStatusIs(int status) => Assert.Equal(status, (int)demo.Response!.StatusCode);

  [Then(@"^(ACME-\d+) has no refinement$")]
  public async Task ThenHasNoRefinement(string key)
  {
    var view = await Client().GetFromJsonAsync<RefinementViewDto>($"/api/refinements/{key}", Json);
    Assert.Null(view!.Refinement);
  }

  private HttpClient Client() => demo.RequireApp().CreateClient();

  // The body is buffered, so several Then steps can read one response.
  private async Task<T> ReadAsync<T>()
  {
    Assert.Equal(HttpStatusCode.OK, demo.Response!.StatusCode);
    await demo.Response.Content.LoadIntoBufferAsync();
    return JsonSerializer.Deserialize<T>(await demo.Response.Content.ReadAsStringAsync(), Json)!;
  }

  private async Task<T> WriteAsync<T>(HttpMethod method, string path, object? body)
  {
    using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: Json) };
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    demo.Response = await Client().SendAsync(request);
    Assert.True(demo.Response.IsSuccessStatusCode, await demo.Response.Content.ReadAsStringAsync());
    return (await demo.Response.Content.ReadFromJsonAsync<T>(Json))!;
  }
}
