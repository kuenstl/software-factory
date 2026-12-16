namespace Factory.Core.Review;

/// <summary>
/// What happened to a posted finding (REQ-007 AC15, ADR-h9xg): the lines it was about, and whether a later version of
/// the file still has them. Pure.
/// </summary>
public static class FindingOutcome
{
  /// <summary>The lines before and after a finding's line that belong to its snippet: the reviewer's agreement distance.</summary>
  public const int Around = ReviewRules.AgreementDistance;

  /// <summary>The finding's line (1-based) and up to <see cref="Around"/> lines each side; empty when the line is not in the file.</summary>
  public static string Snippet(string content, int line)
  {
    var lines = Lines(content);
    if (line < 1 || line > lines.Length)
    {
      return "";
    }

    var from = Math.Max(1, line - Around);
    var to = Math.Min(lines.Length, line + Around);
    return string.Join('\n', lines[(from - 1)..to]);
  }

  /// <summary>
  /// Whether a later version of the file shows the finding was acted on: the pull request no longer changes the file
  /// (<paramref name="content"/> is <c>null</c>), or the snippet's lines are no longer there, in order.
  /// </summary>
  /// <returns><c>false</c> for a finding without a snippet: nothing to compare.</returns>
  public static bool ActedOn(string snippet, string? content) =>
    snippet.Length > 0 && (content is null || !("\n" + string.Join('\n', Lines(content)) + "\n").Contains("\n" + snippet + "\n", StringComparison.Ordinal));

  /// <summary>
  /// Whether a posted finding on <paramref name="path"/> was acted on, from a later review: the files it read
  /// (<paramref name="read"/>) and the files the pull request still changes (<paramref name="changed"/>). A file the pull
  /// request still changes but the review did not read (read through a link, too large) says nothing, so it is not acted on.
  /// </summary>
  public static bool ActedOn(string snippet, string path, IReadOnlyDictionary<string, string> read, IReadOnlySet<string> changed) =>
    read.TryGetValue(path, out var content) ? ActedOn(snippet, content) : !changed.Contains(path) && ActedOn(snippet, null);

  private static string[] Lines(string content) => content.Replace("\r", "").Split('\n');
}
