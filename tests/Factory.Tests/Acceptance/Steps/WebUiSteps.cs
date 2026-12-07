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

  [Given("the factory runs in demo mode before the UI is built")]
  public void GivenDemoModeBeforeTheUiIsBuilt()
  {
    demo.Ui = new TempDirectory();
    demo.App = new DemoApp { UiDirectory = Path.Combine(demo.Ui.Path, "ui") };
    _ = demo.App.Server; // start the backend while the folder does not exist
  }

  [When("the UI is built")]
  public void WhenTheUiIsBuilt()
  {
    var ui = Path.Combine(demo.Ui!.Path, "ui");
    Directory.CreateDirectory(Path.Combine(ui, "_app"));
    File.WriteAllText(Path.Combine(ui, "index.html"), BuiltIndex);
    File.WriteAllText(Path.Combine(ui, "_app", "start.js"), "export {};");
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

  [Then("^every page of the Blazor UI has a page under ui/src/routes$")]
  public void ThenEveryBlazorPageHasAUiRoute() =>
    Assert.Empty(UiSource.BlazorPages().Except(UiSource.RouteSections()));

  [Then("^the UI links every page of the Blazor UI inside itself$")]
  public void ThenTheUiLinksEveryPageInsideItself() =>
    Assert.Empty(UiSource.BlazorPages().Except(UiSource.PortedPages()));

  [Then("^no file under ui/src renders HTML from data$")]
  public void ThenNoFileRendersHtml() => Assert.Empty(UiSource.FilesRenderingHtml());
}
