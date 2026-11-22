using System.Text.RegularExpressions;

namespace Factory.Core.Review;

/// <summary>Glob matching for <c>risk-zones.yaml</c>: <c>**</c> any folders, <c>*</c> within one name, <c>?</c> one character. Pure.</summary>
public static class PathGlob
{
  public static bool IsMatch(string pattern, string path) =>
    Regex.IsMatch(path.Replace('\\', '/'), ToRegex(pattern), RegexOptions.CultureInvariant);

  private static string ToRegex(string pattern)
  {
    var regex = new System.Text.StringBuilder("^");
    for (var i = 0; i < pattern.Length; i++)
    {
      var c = pattern[i];
      if (c == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
      {
        var slash = i + 2 < pattern.Length && pattern[i + 2] == '/';
        regex.Append(slash ? "(?:.*/)?" : ".*");
        i += slash ? 2 : 1;
      }
      else
      {
        regex.Append(c switch
        {
          '*' => "[^/]*",
          '?' => "[^/]",
          _ => Regex.Escape(c.ToString()),
        });
      }
    }

    return regex.Append('$').ToString();
  }
}
