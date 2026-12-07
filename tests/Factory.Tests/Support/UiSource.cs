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
  /// The route of every Blazor page in <c>Factory.Web/Components/Pages</c>, without the leading slash and
  /// with each parameter as <c>*</c> (<c>refinement/*</c>), <c>""</c> for the overview; without the framework's
  /// error and not-found pages, which the UI has as <c>+error.svelte</c>.
  /// </summary>
  public static IReadOnlyList<string> BlazorRoutes() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("src", "Factory.Web", "Components", "Pages"), "*.razor")
      .SelectMany(f => PageDirective().Matches(File.ReadAllText(f)).Select(m => m.Groups["route"].Value))
      .Where(r => r is not ("Error" or "not-found"))
      .Select(r => BlazorParameter().Replace(r, "*"))
      .Distinct()
      .Order(StringComparer.Ordinal)
      .ToList();

  /// <summary>The first path segment of every Blazor page, <c>""</c> for the overview.</summary>
  public static IReadOnlyList<string> BlazorPages() =>
    BlazorRoutes().Select(r => r.Split('/')[0]).Distinct().ToList();

  /// <summary>
  /// The route of every page under <c>ui/src/routes</c> in the shape of <see cref="BlazorRoutes"/>: each
  /// parameter <c>[key]</c> as <c>*</c>, an optional one <c>[[night]]</c> as both the route with and without it.
  /// </summary>
  public static IReadOnlyList<string> UiRoutes()
  {
    var routes = RepositoryRoot.Combine("ui", "src", "routes");
    return Directory.EnumerateFiles(routes, "+page.svelte", SearchOption.AllDirectories)
      .Select(f => Path.GetRelativePath(routes, Path.GetDirectoryName(f)!).Replace('\\', '/'))
      .SelectMany(RouteShapes)
      .Distinct()
      .Order(StringComparer.Ordinal)
      .ToList();
  }

  /// <summary>
  /// The routes a directory under <c>ui/src/routes</c> serves, as <see cref="UiRoutes"/> writes them:
  /// <c>"."</c> is <c>""</c>, <c>refinement/[key]</c> is <c>refinement/*</c>, <c>morning-report/[[night]]</c>
  /// is both <c>morning-report</c> and <c>morning-report/*</c>.
  /// </summary>
  public static IReadOnlyList<string> RouteShapes(string directory)
  {
    var shapes = new List<string> { "" };
    var segments = directory == "." ? Array.Empty<string>() : directory.Split('/');
    foreach (var segment in segments)
    {
      if (segment.StartsWith("[[", StringComparison.Ordinal))
      {
        shapes = shapes.SelectMany(s => new[] { s, Join(s, "*") }).ToList();
      }
      else
      {
        var part = segment.StartsWith('[') ? "*" : segment;
        shapes = shapes.Select(s => Join(s, part)).ToList();
      }
    }

    return shapes;
  }

  private static string Join(string route, string segment) => route == "" ? segment : $"{route}/{segment}";

  /// <summary>The pages the UI links inside itself: <c>PORTED_PAGES</c> in <c>ui/src/lib/routes.ts</c> (REQ-020 AC5).</summary>
  public static IReadOnlyList<string> PortedPages()
  {
    var source = File.ReadAllText(RepositoryRoot.Combine("ui", "src", "lib", "routes.ts"));
    var list = PortedPagesList().Match(source);
    return list.Success ? Quoted().Matches(list.Groups["items"].Value).Select(m => m.Groups["value"].Value).ToList() : [];
  }

  [GeneratedRegex(@"^@page ""/(?<route>[^""]*)""", RegexOptions.Multiline)]
  private static partial Regex PageDirective();

  [GeneratedRegex(@"\{[^}]*\}")]
  private static partial Regex BlazorParameter();

  [GeneratedRegex(@"PORTED_PAGES[^=]*=\s*\[(?<items>[^\]]*)\]")]
  private static partial Regex PortedPagesList();

  [GeneratedRegex(@"'(?<value>[^']*)'")]
  private static partial Regex Quoted();
}
