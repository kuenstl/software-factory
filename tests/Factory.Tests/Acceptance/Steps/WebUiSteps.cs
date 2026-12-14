using Factory.Tests.Support;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of WebUi.feature (REQ-020): the backend serves the built Svelte UI at the root.</summary>
[Binding]
public sealed class WebUiSteps(DemoContext demo)
{
  /// <summary>Stands in for the output of <c>npm run build</c>: the tests never need Node.</summary>
  public const string BuiltIndex = "<!doctype html><title>Software Factory</title><div id=\"svelte\"></div>";

  /// <summary>Stands in for a script of the built UI.</summary>
  public const string BuiltScript = "export const start = 1;";

  [Given("the factory runs in demo mode with a built UI")]
  public void GivenDemoModeWithABuiltUi()
  {
    demo.Ui = new TempDirectory();
    File.WriteAllText(Path.Combine(demo.Ui.Path, "index.html"), BuiltIndex);
    Directory.CreateDirectory(Path.Combine(demo.Ui.Path, "_app"));
    File.WriteAllText(Path.Combine(demo.Ui.Path, "_app", "start.js"), BuiltScript);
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

  [When("the browser opens {word} accepting gzip")]
  public async Task WhenTheBrowserOpensAcceptingGzip(string path)
  {
    using var request = new HttpRequestMessage(HttpMethod.Get, path);
    request.Headers.AcceptEncoding.ParseAdd("gzip, deflate, br");
    demo.Response = await demo.RequireApp().CreateClient().SendAsync(request);
  }

  [Then("the response is the UI's script as JavaScript")]
  public async Task ThenTheResponseIsTheScript()
  {
    Assert.True(demo.Response!.IsSuccessStatusCode, $"status {(int)demo.Response.StatusCode}");
    Assert.Equal("text/javascript", demo.Response.Content.Headers.ContentType?.MediaType);
    Assert.Equal(BuiltScript, await demo.Response.Content.ReadAsStringAsync());
  }

  [Then("^the backend project keeps ui out of its static web assets$")]
  public void ThenTheProjectKeepsTheUiOutOfStaticWebAssets() =>
    Assert.Contains("<Content Remove=\"wwwroot/ui/**\" />", UiSource.WebProject());

  [Then("^the backend project publishes the built UI$")]
  public void ThenTheProjectPublishesTheUi() =>
    Assert.Contains("RelativePath=\"wwwroot/ui/%(RecursiveDir)%(Filename)%(Extension)\"", UiSource.WebProject());

  [Then("the response is the UI's index.html")]
  public async Task ThenTheResponseIsTheIndex()
  {
    Assert.True(demo.Response!.IsSuccessStatusCode, $"status {(int)demo.Response.StatusCode}");
    Assert.Equal("text/html", demo.Response.Content.Headers.ContentType?.MediaType);
    Assert.Equal(BuiltIndex, await demo.Response.Content.ReadAsStringAsync());
  }

  [Then("^the backend has no pages of its own$")]
  public void ThenTheBackendHasNoPages() => Assert.Empty(UiSource.BackendPages());

  [Then("^ui/src/routes has the pages (.+)$")]
  public void ThenTheUiHasThePages(string pages)
  {
    var expected = pages.Split([", ", " and "], StringSplitOptions.None).Select(p => p.TrimStart('/'));
    Assert.Empty(expected.Except(UiSource.RouteSections()));
  }

  [Then(@"^ui/src/routes has the page (\S+)$")]
  public void ThenTheUiHasThePage(string route) =>
    Assert.True(File.Exists(RepositoryRoot.Combine(["ui", "src", "routes", .. route.Split('/'), "+page.svelte"])), $"ui/src/routes/{route} has no +page.svelte");

  [Then("^every page under ui/src/routes is opened by a spec under ui/e2e$")]
  public void ThenEveryPageHasAnEndToEndTest() =>
    Assert.Empty(UiSource.RouteSections().Except(UiSource.EndToEndPages()));

  [Then("^every page under ui/src/routes below a list page shows a breadcrumb to it$")]
  public void ThenEveryDetailPageShowsABreadcrumb() => Assert.Empty(UiSource.PagesWithoutBreadcrumb());

  [Then("^the sidebar of the UI has a theme button that goes through System, Light and Dark$")]
  public void ThenTheSidebarOffersTheThemes() => Assert.True(UiSource.OffersThemeSwitch(), "ui/src/routes/+layout.svelte renders no theme button over the themes of ui/src/lib/theme.ts");

  [Then("^the UI applies the saved theme before its first paint$")]
  public void ThenTheSavedThemeIsAppliedBeforePaint() => Assert.True(UiSource.AppliesThemeBeforePaint(), "ui/src/app.html does not set data-theme from the saved theme in its head");

  [Then("^no file under ui/src renders HTML from data$")]
  public void ThenNoFileRendersHtml() => Assert.Empty(UiSource.FilesRenderingHtml());
}
