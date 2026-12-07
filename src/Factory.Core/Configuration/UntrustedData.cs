namespace Factory.Core.Configuration;

/// <summary>
/// Delimits text from tickets, specs, PR comments and repositories before it
/// goes into a prompt or a bundle (QUAL-004). The text cannot end the block
/// early: any closing tag inside it is defused.
/// </summary>
public static class UntrustedData
{
  public const string ClosingTag = "</untrusted-data>";

  /// <summary>Wraps <paramref name="text"/> in an <c>untrusted-data</c> block naming its <paramref name="source"/>.</summary>
  public static string Wrap(string source, string text) =>
    $"<untrusted-data source=\"{Attribute(source)}\">\n{Defuse(text).TrimEnd('\n')}\n{ClosingTag}";

  // The source can be untrusted too (a file path from a patch): it must not end the attribute or the tag.
  private static string Attribute(string source) =>
    new string(source.Select(c => char.IsControl(c) ? ' ' : c).ToArray())
      .Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");

  // "</untrusted-data" (any case) becomes "<\/untrusted-data": readable, but no longer a closing tag.
  private static string Defuse(string text)
  {
    var result = text;
    var index = result.IndexOf("</untrusted-data", StringComparison.OrdinalIgnoreCase);
    while (index >= 0)
    {
      result = result[..(index + 1)] + "\\" + result[(index + 1)..];
      index = result.IndexOf("</untrusted-data", index + 2, StringComparison.OrdinalIgnoreCase);
    }

    return result;
  }
}
