using System.Net;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;

namespace Factory.Tests.Web;

/// <summary>REQ-020: the backend serves the built Svelte UI at the root.</summary>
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
  [InlineData("/")]
  [InlineData("/audit")]
  [InlineData("/refinement/ACME-101")]
  [InlineData("/implementation")]
  [InlineData("/metrics")]
  public async Task Page_WhenOpened_ShouldBeTheIndex(string path)
  {
    var html = await _app.CreateClient().GetStringAsync(path);

    Assert.Equal(WebUiSteps.BuiltIndex, html);
  }

  [Fact]
  public async Task File_WhenItExists_ShouldBeServed()
  {
    var response = await _app.CreateClient().GetAsync("/_app/start.js");

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal("export {};", await response.Content.ReadAsStringAsync());
  }

  [Fact]
  public async Task File_WhenMissing_ShouldBeNotFound()
  {
    var response = await _app.CreateClient().GetAsync("/_app/missing.js");

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task Page_WhenTheUiIsNotBuilt_ShouldBeNotFoundWithAHint()
  {
    using var empty = new TempDirectory();
    using var app = new DemoApp { UiDirectory = empty.Path };

    var response = await app.CreateClient().GetAsync("/audit");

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
    Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/_app/start.js")).StatusCode);

    Directory.CreateDirectory(Path.Combine(ui, "_app"));
    File.WriteAllText(Path.Combine(ui, "_app", "start.js"), "export {};");

    Assert.Equal("export {};", await client.GetStringAsync("/_app/start.js"));
  }

  [Theory]
  [InlineData("/api/does-not-exist")]
  [InlineData("/api/refinements/ACME-101/unknown")]
  public async Task ApiPath_WhenUnknown_ShouldBeNotFoundAndNotTheIndex(string path)
  {
    var response = await _app.CreateClient().GetAsync(path);

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    Assert.NotEqual(WebUiSteps.BuiltIndex, await response.Content.ReadAsStringAsync());
  }

  [Fact]
  public async Task Healthz_WhenTheUiIsServedAtTheRoot_ShouldStillAnswerOk() =>
    Assert.Equal("ok", await _app.CreateClient().GetStringAsync("/healthz"));

  [Theory]
  [InlineData("<p>{@html ticket.description}</p>")]
  [InlineData("element.innerHTML = comment;")]
  public void RendersHtml_WhenTheSourceRendersAStringAsHtml_ShouldBeTrue(string source) =>
    Assert.True(UiSource.RendersHtml(source));

  [Fact]
  public void RendersHtml_WhenTheSourceShowsText_ShouldBeFalse() =>
    Assert.False(UiSource.RendersHtml("<p>{ticket.description}</p>"));

  [Fact]
  public void OpenedSections_WhenASpecOpensPages_ShouldBeTheirFirstSegments() =>
    Assert.Equal(["", "refinement", "plan", "audit"], UiSource.OpenedSections("await page.goto('/');\nawait page.goto('/refinement/ACME-101');\nawait page.goto( `/plan/${key}`);\nawait page.goto('/audit?ticket=ACME-101');\nawait request.get('/api/health');"));

  [Fact]
  public void ShowsBreadcrumb_WhenAnImportedComponentRendersIt_ShouldBeTrue() =>
    Assert.True(UiSource.ShowsBreadcrumb("import Chat from '#lib/components/Chat.svelte';\n<Chat />", name => name == "Chat.svelte" ? "<Breadcrumb section=\"refinement\" current=\"ACME-101\" />" : ""));

  [Fact]
  public void ShowsBreadcrumb_WhenNeitherThePageNorItsComponentsRenderIt_ShouldBeFalse() =>
    Assert.False(UiSource.ShowsBreadcrumb("import Icon from '#lib/components/Icon.svelte';\n<h1>Plan</h1>", _ => "<svg />"));

  public void Dispose()
  {
    _app.Dispose();
    _ui.Dispose();
  }
}
