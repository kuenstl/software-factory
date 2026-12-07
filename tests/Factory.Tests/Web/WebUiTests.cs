using System.Net;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;

namespace Factory.Tests.Web;

/// <summary>REQ-020: the backend serves the built Svelte UI under /ui/.</summary>
public sealed class WebUiTests : IDisposable
{
  private readonly TempDirectory _ui = new();
  private readonly DemoApp _app;

  public WebUiTests()
  {
    File.WriteAllText(Path.Combine(_ui.Path, "index.html"), WebUiSteps.BuiltIndex);
    Directory.CreateDirectory(Path.Combine(_ui.Path, "_app"));
    File.WriteAllText(Path.Combine(_ui.Path, "_app", "start.js"), "export {};");
    _app = new DemoApp { UiDirectory = _ui.Path };
  }

  [Theory]
  [InlineData("/ui")]
  [InlineData("/ui/")]
  [InlineData("/ui/audit")]
  [InlineData("/ui/refinement/ACME-101")]
  public async Task Page_WhenOpened_ShouldBeTheIndex(string path)
  {
    var html = await _app.CreateClient().GetStringAsync(path);

    Assert.Equal(WebUiSteps.BuiltIndex, html);
  }

  [Fact]
  public async Task File_WhenItExists_ShouldBeServed()
  {
    var response = await _app.CreateClient().GetAsync("/ui/_app/start.js");

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal("export {};", await response.Content.ReadAsStringAsync());
  }

  [Fact]
  public async Task File_WhenMissing_ShouldBeNotFound()
  {
    var response = await _app.CreateClient().GetAsync("/ui/_app/missing.js");

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task Page_WhenTheUiIsNotBuilt_ShouldBeNotFoundWithAHint()
  {
    using var empty = new TempDirectory();
    using var app = new DemoApp { UiDirectory = empty.Path };

    var response = await app.CreateClient().GetAsync("/ui/audit");

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    Assert.Contains("npm run build", await response.Content.ReadAsStringAsync());
  }

  [Fact]
  public async Task File_WhenTheUiIsBuiltAfterTheStart_ShouldBeServedWithoutARestart()
  {
    using var parent = new TempDirectory();
    var ui = Path.Combine(parent.Path, "ui");
    using var app = new DemoApp { UiDirectory = ui };
    var client = app.CreateClient();
    Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/ui/_app/start.js")).StatusCode);

    Directory.CreateDirectory(Path.Combine(ui, "_app"));
    File.WriteAllText(Path.Combine(ui, "_app", "start.js"), "export {};");

    Assert.Equal("export {};", await client.GetStringAsync("/ui/_app/start.js"));
  }

  [Theory]
  [InlineData("<p>{@html ticket.description}</p>")]
  [InlineData("element.innerHTML = comment;")]
  public void RendersHtml_WhenTheSourceRendersAStringAsHtml_ShouldBeTrue(string source) =>
    Assert.True(UiSource.RendersHtml(source));

  [Fact]
  public void RendersHtml_WhenTheSourceShowsText_ShouldBeFalse() =>
    Assert.False(UiSource.RendersHtml("<p>{ticket.description}</p>"));

  [Theory]
  [InlineData(".", new[] { "" })]
  [InlineData("refinement", new[] { "refinement" })]
  [InlineData("refinement/[key]", new[] { "refinement/*" })]
  [InlineData("morning-report/[[night]]", new[] { "morning-report", "morning-report/*" })]
  public void RouteShapes_WhenGivenARouteDirectory_ShouldWriteItLikeABlazorRoute(string directory, string[] expected) =>
    Assert.Equal(expected, UiSource.RouteShapes(directory));

  [Fact]
  public void BlazorRoutes_WhenAPageHasAParameter_ShouldKeepItsWholeRoute() =>
    Assert.Contains("refinement/*", UiSource.BlazorRoutes());

  public void Dispose()
  {
    _app.Dispose();
    _ui.Dispose();
  }
}
