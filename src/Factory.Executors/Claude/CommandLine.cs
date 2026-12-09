using System.Text;

namespace Factory.Executors.Claude;

/// <summary>
/// Splits a command the policy allowed into program and arguments, so it runs without a shell.
/// Double and single quotes group words, as in a POSIX shell; nothing else is interpreted
/// (the policy already denies chaining, pipes, redirection and substitution).
/// </summary>
internal static class CommandLine
{
  /// <exception cref="ArgumentException">A quote is not closed, or the command is empty.</exception>
  public static IReadOnlyList<string> Split(string command)
  {
    var words = new List<string>();
    var word = new StringBuilder();
    var inWord = false;
    char? quote = null;
    foreach (var c in command)
    {
      if (quote is not null)
      {
        if (c == quote)
        {
          quote = null;
        }
        else
        {
          word.Append(c);
        }
      }
      else if (c is '"' or '\'')
      {
        quote = c;
        inWord = true;
      }
      else if (char.IsWhiteSpace(c))
      {
        if (inWord)
        {
          words.Add(word.ToString());
          word.Clear();
          inWord = false;
        }
      }
      else
      {
        word.Append(c);
        inWord = true;
      }
    }

    if (quote is not null)
    {
      throw new ArgumentException("the command has an unclosed quote");
    }

    if (inWord)
    {
      words.Add(word.ToString());
    }

    return words.Count > 0 ? words : throw new ArgumentException("empty command");
  }
}
