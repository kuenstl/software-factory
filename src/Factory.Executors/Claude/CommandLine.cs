using System.Text;

namespace Factory.Executors.Claude;

/// <summary>
/// Splits a command into program and arguments, so it runs without a shell. Quoting works as in a
/// POSIX shell: single quotes keep everything literally; inside double quotes a backslash escapes
/// <c>"</c>, <c>\</c>, <c>$</c> and <c>`</c>; outside quotes a backslash escapes the next character.
/// Nothing else is interpreted (the policy denies chaining, pipes, redirection and substitution).
/// The policy decides on <see cref="Canonical"/> of these words, so it sees what runs (ADR-0037).
/// </summary>
internal static class CommandLine
{
  /// <exception cref="ArgumentException">A quote is not closed, the command ends in a backslash, or it is empty.</exception>
  public static IReadOnlyList<string> Split(string command)
  {
    var words = new List<string>();
    var word = new StringBuilder();
    var inWord = false;
    char? quote = null;
    for (var i = 0; i < command.Length; i++)
    {
      var c = command[i];
      if (quote == '\'')
      {
        if (c == '\'')
        {
          quote = null;
        }
        else
        {
          word.Append(c);
        }
      }
      else if (quote == '"')
      {
        if (c == '"')
        {
          quote = null;
        }
        else if (c == '\\' && i + 1 < command.Length && command[i + 1] is '"' or '\\' or '$' or '`')
        {
          word.Append(command[++i]);
        }
        else
        {
          word.Append(c);
        }
      }
      else if (c == '\\')
      {
        if (i + 1 >= command.Length)
        {
          throw new ArgumentException("the command ends in a backslash");
        }

        word.Append(command[++i]);
        inWord = true;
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

  /// <summary>
  /// The words joined by single spaces: the text the tool policy decides on. A word with
  /// whitespace in it is split again here, which only ever gives the policy more words to deny on.
  /// </summary>
  /// <exception cref="ArgumentException">The program itself contains whitespace, so no policy pattern could name it.</exception>
  public static string Canonical(IReadOnlyList<string> words)
  {
    if (words[0].Length == 0 || words[0].Any(char.IsWhiteSpace))
    {
      throw new ArgumentException("the program name is empty or contains whitespace");
    }

    return string.Join(' ', words);
  }

  /// <summary>
  /// The program to start: a path with a folder in it (<c>./build.sh</c>, <c>scripts/test.sh</c>) is
  /// the workspace's file, not one next to the orchestrator; a bare name (<c>dotnet</c>) is looked up on PATH.
  /// </summary>
  public static string Program(string workspace, string program) =>
    program.Contains('/') || program.Contains('\\') ? Path.GetFullPath(program, workspace) : program;
}
