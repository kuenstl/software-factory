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
  /// The first path segment of every Blazor page in <c>Factory.Web/Components/Pages</c>, <c>""</c> for the
  /// overview; without the framework's error and not-found pages, which the UI has as <c>+error.svelte</c>.
  /// </summary>
  public static IReadOnlyList<string> BlazorPages() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("src", "Factory.Web", "Components", "Pages"), "*.razor")
      .SelectMany(f => PageDirective().Matches(File.ReadAllText(f)).Select(m => m.Groups["first"].Value))
      .Where(p => p is not ("Error" or "not-found"))
      .Distinct()
      .Order(StringComparer.Ordinal)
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

  /// <summary>The pages the UI links inside itself: <c>PORTED_PAGES</c> in <c>ui/src/lib/routes.ts</c> (REQ-020 AC5).</summary>
  public static IReadOnlyList<string> PortedPages()
  {
    var source = File.ReadAllText(RepositoryRoot.Combine("ui", "src", "lib", "routes.ts"));
    var list = PortedPagesList().Match(source);
    return list.Success ? Quoted().Matches(list.Groups["items"].Value).Select(m => m.Groups["value"].Value).ToList() : [];
  }

  /// <summary>The backend's project file, which decides how the built UI is served and published (ADR-0027).</summary>
  public static string WebProject() =>
    File.ReadAllText(RepositoryRoot.Combine("src", "Factory.Web", "Factory.Web.csproj"));

  /// <summary>
  /// The first path segment of every page a Playwright spec in <c>ui/e2e</c> opens directly with
  /// <c>page.goto('/ui/…')</c>, <c>""</c> for the overview (REQ-020 AC7, ADR-0027).
  /// </summary>
  public static IReadOnlyList<string> EndToEndPages() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("ui", "e2e"), "*.spec.ts")
      .SelectMany(f => OpenedSections(File.ReadAllText(f)))
      .Distinct()
      .Order(StringComparer.Ordinal)
      .ToList();

  /// <summary>The first path segment of every UI route a spec's source opens with <c>goto('/ui/…')</c>.</summary>
  public static IEnumerable<string> OpenedSections(string source) =>
    OpenedPage().Matches(source).Select(m => m.Groups["route"].Value.Split('/', '?', '#')[0]);

  [GeneratedRegex(@"\.goto\(\s*['`]/ui/(?<route>[^'`]*)['`]")]
  private static partial Regex OpenedPage();

  [GeneratedRegex(@"^@page ""/(?<first>[^/""]*)", RegexOptions.Multiline)]
  private static partial Regex PageDirective();

  [GeneratedRegex(@"PORTED_PAGES[^=]*=\s*\[(?<items>[^\]]*)\]")]
  private static partial Regex PortedPagesList();

  [GeneratedRegex(@"'(?<value>[^']*)'")]
  private static partial Regex Quoted();
}
