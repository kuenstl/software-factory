using System.Text.RegularExpressions;

namespace Factory.Core.Review;

/// <summary>What surrounds a hunk: the enclosing member, or the hunk with a few lines around it.</summary>
/// <param name="Name">The member's name, or <c>null</c> when nothing encloses the hunk.</param>
public sealed record HunkContext(string? Name, int FromLine, int ToLine, string Text);

/// <summary>
/// Finds the function or method around a hunk in the new file version (REQ-007 AC8).
/// A C# heuristic: a member declaration above the hunk whose braces (or
/// expression body) reach the hunk. Pure.
/// </summary>
public static partial class CodeContext
{
  public const int Around = 5;

  /// <param name="file">The new file version, split into lines (line 1 is index 0).</param>
  public static HunkContext Find(IReadOnlyList<string> file, int from, int to)
  {
    for (var start = Math.Min(from, file.Count) - 1; start >= 0; start--)
    {
      if (IsComment(file[start]))
      {
        continue;
      }

      if (TypeDeclaration().IsMatch(file[start]))
      {
        break; // a hunk directly in a type, between members: no member encloses it
      }

      var match = MemberDeclaration().Match(file[start]);
      if (!match.Success)
      {
        continue;
      }

      var end = EndOf(file, start);
      if (end + 1 >= from)
      {
        return Slice(file, match.Groups["name"].Value, start + 1, Math.Max(end + 1, to));
      }

      break; // the nearest member above ends before the hunk: the hunk is between members
    }

    return Slice(file, null, Math.Max(1, from - Around), Math.Min(file.Count, to + Around));
  }

  // The 0-based line where the member that starts at `start` ends.
  private static int EndOf(IReadOnlyList<string> file, int start)
  {
    var depth = 0;
    var opened = false;
    for (var i = start; i < file.Count; i++)
    {
      var line = StripStrings(file[i]);
      foreach (var c in line)
      {
        if (c == '{')
        {
          depth++;
          opened = true;
        }
        else if (c == '}')
        {
          depth--;
        }
      }

      if (opened && depth <= 0)
      {
        return i;
      }

      if (!opened && line.TrimEnd().EndsWith(';'))
      {
        return i; // expression-bodied or abstract member
      }
    }

    return file.Count - 1;
  }

  private static HunkContext Slice(IReadOnlyList<string> file, string? name, int from, int to)
  {
    to = Math.Min(to, file.Count);
    var text = string.Join('\n', Enumerable.Range(from, Math.Max(0, to - from + 1)).Select(n => $"{n,4}: {file[n - 1]}"));
    return new HunkContext(name, from, to, text);
  }

  private static bool IsComment(string line) =>
    line.TrimStart() is var t && (t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith("/*", StringComparison.Ordinal) || t.StartsWith('*'));

  private static string StripStrings(string line) => StringLiteral().Replace(line, "\"\"");

  // A method, constructor, property or local function: modifiers, a type, a name, then "(" or "=>" or "{".
  [GeneratedRegex(@"^\s*(?:(?:public|private|protected|internal|static|async|override|virtual|sealed|partial|readonly|extern|unsafe|new)\s+)+[\w<>\[\],.?\s]*?\b(?<name>\w+)\s*(?:<[^>]*>)?\s*(?:\(|=>|\{|$)")]
  private static partial Regex MemberDeclaration();

  [GeneratedRegex(@"^\s*(?:(?:public|private|protected|internal|static|sealed|abstract|partial|readonly|ref|file|unsafe|new)\s+)*(?:class|struct|record|interface|enum|namespace)\s+\w+")]
  private static partial Regex TypeDeclaration();

  [GeneratedRegex("\"(?:[^\"\\\\]|\\\\.)*\"")]
  private static partial Regex StringLiteral();
}
