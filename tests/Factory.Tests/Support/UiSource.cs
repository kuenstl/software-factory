using System.Text.RegularExpressions;

namespace Factory.Tests.Support;

/// <summary>Reads the Svelte UI's sources in <c>ui/src</c> (REQ-020).</summary>
public static partial class UiSource
{
  /// <summary>
  /// Files that render a string as HTML: Svelte's <c>{@html}</c> tag, or <c>innerHTML</c> /
  /// <c>outerHTML</c> / <c>insertAdjacentHTML</c> from script. Untrusted text must stay text (QUAL-004).
  /// </summary>
  public static IReadOnlyList<string> FilesRenderingHtml() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("ui", "src"), "*", SearchOption.AllDirectories)
      .Where(f => f.EndsWith(".svelte", StringComparison.Ordinal) || f.EndsWith(".ts", StringComparison.Ordinal) || f.EndsWith(".js", StringComparison.Ordinal))
      .Where(f => !f.EndsWith(".test.ts", StringComparison.Ordinal))
      .Where(f => RendersHtml(File.ReadAllText(f)))
      .Select(f => Path.GetRelativePath(RepositoryRoot.Path, f))
      .ToList();

  public static bool RendersHtml(string source) =>
    source.Contains("{@html", StringComparison.Ordinal)
    || source.Contains("innerHTML", StringComparison.Ordinal)
    || source.Contains("outerHTML", StringComparison.Ordinal)
    || source.Contains("insertAdjacentHTML", StringComparison.Ordinal);

  /// <summary>
  /// Razor components or pages in the backend: there should be none, the UI in <c>ui/</c> is the
  /// only UI (ADR-0028).
  /// </summary>
  public static IReadOnlyList<string> BackendPages() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("src"), "*.*", SearchOption.AllDirectories)
      .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cshtml", StringComparison.Ordinal))
      .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
      .Select(f => Path.GetRelativePath(RepositoryRoot.Path, f))
      .ToList();

  /// <summary>The first path segment of every page under <c>ui/src/routes</c>, <c>""</c> for the root page.</summary>
  public static IReadOnlyList<string> RouteSections()
  {
    var routes = RepositoryRoot.Combine("ui", "src", "routes");
    return Directory.EnumerateFiles(routes, "+page.svelte", SearchOption.AllDirectories)
      .Select(f => Path.GetRelativePath(routes, Path.GetDirectoryName(f)!).Replace('\\', '/'))
      .Select(d => d == "." ? "" : d.Split('/')[0])
      .Distinct()
      .ToList();
  }

  /// <summary>
  /// Pages below a list page (e.g. <c>plan/[key]</c> below <c>plan</c>) that show no breadcrumb:
  /// neither the page nor a component it imports from <c>#lib/components</c> renders
  /// <c>&lt;Breadcrumb</c> (REQ-020 AC8).
  /// </summary>
  public static IReadOnlyList<string> PagesWithoutBreadcrumb()
  {
    var routes = RepositoryRoot.Combine("ui", "src", "routes");
    var components = RepositoryRoot.Combine("ui", "src", "lib", "components");
    return Directory.EnumerateFiles(routes, "+page.svelte", SearchOption.AllDirectories)
      .Select(f => (File: f, Route: Path.GetRelativePath(routes, Path.GetDirectoryName(f)!).Replace('\\', '/')))
      .Where(p => p.Route.Contains('/', StringComparison.Ordinal) && File.Exists(Path.Combine(routes, p.Route.Split('/')[0], "+page.svelte")))
      .Where(p => !ShowsBreadcrumb(File.ReadAllText(p.File), name => File.ReadAllText(Path.Combine(components, name))))
      .Select(p => p.Route)
      .ToList();
  }

  /// <summary>
  /// Whether a page's source renders the breadcrumb itself or through one of the components it
  /// imports from <c>#lib/components</c>, read with <paramref name="readComponent"/>.
  /// </summary>
  public static bool ShowsBreadcrumb(string page, Func<string, string> readComponent) =>
    page.Contains("<Breadcrumb", StringComparison.Ordinal)
    || ImportedComponent().Matches(page).Any(m => m.Groups["name"].Value != "Breadcrumb.svelte" && readComponent(m.Groups["name"].Value).Contains("<Breadcrumb", StringComparison.Ordinal));

  [GeneratedRegex(@"from\s+'#lib/components/(?<name>[A-Za-z]+\.svelte)'")]
  private static partial Regex ImportedComponent();

  /// <summary>
  /// Whether the root layout renders the theme button over the themes System, Light and Dark of
  /// <c>ui/src/lib/theme.ts</c> (REQ-020 AC9).
  /// </summary>
  public static bool OffersThemeSwitch()
  {
    var layout = File.ReadAllText(RepositoryRoot.Combine("ui", "src", "routes", "+layout.svelte"));
    var theme = File.ReadAllText(RepositoryRoot.Combine("ui", "src", "lib", "theme.ts"));
    return layout.Contains("class=\"theme-toggle\"", StringComparison.Ordinal)
      && layout.Contains("chooseTheme(nextTheme(theme))", StringComparison.Ordinal)
      && new[] { "'System'", "'Light'", "'Dark'" }.All(label => theme.Contains(label, StringComparison.Ordinal));
  }

  /// <summary>
  /// Whether <c>ui/src/app.html</c> reads the saved theme (the key of <c>theme.ts</c>) and sets
  /// <c>data-theme</c> in its head, before the page is painted (REQ-020 AC9).
  /// </summary>
  public static bool AppliesThemeBeforePaint()
  {
    var html = File.ReadAllText(RepositoryRoot.Combine("ui", "src", "app.html"));
    var head = html[..Math.Max(0, html.IndexOf("</head>", StringComparison.Ordinal))];
    return head.Contains("localStorage.getItem('factory.theme')", StringComparison.Ordinal)
      && head.Contains("data-theme", StringComparison.Ordinal);
  }

  /// <summary>The backend's project file, which decides how the built UI is served and published (ADR-0027).</summary>
  public static string WebProject() =>
    File.ReadAllText(RepositoryRoot.Combine("src", "Factory.Web", "Factory.Web.csproj"));

  /// <summary>
  /// The first path segment of every page a Playwright spec in <c>ui/e2e</c> opens directly with
  /// <c>page.goto('/…')</c>, <c>""</c> for the overview (REQ-020 AC7, ADR-0027).
  /// </summary>
  public static IReadOnlyList<string> EndToEndPages() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("ui", "e2e"), "*.spec.ts")
      .SelectMany(f => OpenedSections(File.ReadAllText(f)))
      .Distinct()
      .Order(StringComparer.Ordinal)
      .ToList();

  /// <summary>The first path segment of every page a spec's source opens with <c>goto('/…')</c>.</summary>
  public static IEnumerable<string> OpenedSections(string source) =>
    OpenedPage().Matches(source).Select(m => m.Groups["route"].Value.Split('/', '?', '#')[0]);

  [GeneratedRegex(@"\.goto\(\s*['`]/(?<route>[^'`]*)['`]")]
  private static partial Regex OpenedPage();
}
