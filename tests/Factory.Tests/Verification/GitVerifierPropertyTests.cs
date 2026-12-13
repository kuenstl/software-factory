using System.Text;
using Factory.Executors.Verification;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Factory.Tests.Verification;

/// <summary>Properties of the literal <c>git apply --include</c> pattern (REQ-022 AC10), checked with generated paths (REQ-bgg8).</summary>
public class GitVerifierPropertyTests
{
  private static Arbitrary<string> Paths() =>
    Gen.ListOf(Gen.Elements('a', 'Z', '/', '.', ' ', '*', '?', '[', ']', '\\', '-'))
      .Select(chars => new string(chars.ToArray()))
      .ToArbitrary();

  [Property]
  public Property Pattern_ForAnyPath_ShouldUnescapeToThePath() =>
    Prop.ForAll(Paths(), path => Unescape(GitVerifier.Pattern(path)) == path);

  [Property]
  public Property Pattern_ForAnyPath_ShouldLeaveNoWildcardUnescaped() =>
    Prop.ForAll(Paths(), path =>
    {
      var pattern = GitVerifier.Pattern(path);
      for (var i = 0; i < pattern.Length; i++)
      {
        if (pattern[i] == '\\')
        {
          i++; // the escaped character
        }
        else if (pattern[i] is '*' or '?' or '[' or ']')
        {
          return false;
        }
      }

      return true;
    });

  private static string Unescape(string pattern)
  {
    var text = new StringBuilder();
    for (var i = 0; i < pattern.Length; i++)
    {
      text.Append(pattern[i] == '\\' && i + 1 < pattern.Length ? pattern[++i] : pattern[i]);
    }

    return text.ToString();
  }
}
