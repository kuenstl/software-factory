namespace Factory.Tests.Support;

/// <summary>Reads the Svelte UI's sources in <c>ui/src</c> (REQ-020).</summary>
public static class UiSource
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
}
