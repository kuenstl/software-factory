using Factory.Tests.Support;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of WebUi.feature (REQ-020): the backend serves the built Svelte UI under /ui/.</summary>
[Binding]
public sealed class WebUiSteps(DemoContext demo)
{
  /// <summary>Stands in for the output of <c>npm run build</c>: the tests never need Node.</summary>
  public const string BuiltIndex = "<!doctype html><title>Software Factory</title><div id=\"svelte\"></div>";

  [Given("the factory runs in demo mode with a built UI")]
  public void GivenDemoModeWithABuiltUi()
  {
    demo.Ui = new TempDirectory();
    File.WriteAllText(Path.Combine(demo.Ui.Path, "index.html"), BuiltIndex);
    demo.App = new DemoApp { UiDirectory = demo.Ui.Path };
  }

  [When("the browser opens {word}")]
  public async Task WhenTheBrowserOpens(string path) => demo.Response = await demo.RequireApp().CreateClient().GetAsync(path);

  [Then("the response is the UI's index.html")]
  public async Task ThenTheResponseIsTheIndex()
  {
    Assert.True(demo.Response!.IsSuccessStatusCode, $"status {(int)demo.Response.StatusCode}");
    Assert.Equal("text/html", demo.Response.Content.Headers.ContentType?.MediaType);
    Assert.Equal(BuiltIndex, await demo.Response.Content.ReadAsStringAsync());
  }

  [Then("^no file under ui/src renders HTML from data$")]
  public void ThenNoFileRendersHtml() => Assert.Empty(UiSource.FilesRenderingHtml());
}
