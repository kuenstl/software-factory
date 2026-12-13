using System.Text;
using System.Text.RegularExpressions;

namespace Factory.Executors.Verification;

/// <summary>
/// Finds the steps no step definition matches, without building the test project (REQ-qj87 AC17): it reads the
/// expressions of the <c>[Given]</c>, <c>[When]</c>, <c>[Then]</c> and <c>[StepDefinition]</c> attributes in the
/// project's C# files and matches the steps the way Reqnroll does (<c>docs/api-notes/reqnroll.md</c>). An expression it
/// cannot read (a method-name binding, a constant from elsewhere, an alternative in a cucumber expression) matches every
/// step: it may let an unbound step pass, but never calls a bound one unbound.
/// </summary>
public static partial class StepDefinitionScan
{
  /// <summary>
  /// The step definitions' patterns in the C# files below <paramref name="folder"/>, without <c>bin</c> and <c>obj</c>.
  /// A project whose <c>reqnroll.json</c> lists <c>bindingAssemblies</c> has step definitions elsewhere: one pattern then
  /// matches every step.
  /// </summary>
  public static IReadOnlyList<Regex?> Read(string folder)
  {
    if (!Directory.Exists(folder))
    {
      return [];
    }

    var config = Path.Combine(folder, "reqnroll.json");
    if (File.Exists(config) && File.ReadAllText(config).Contains("\"bindingAssemblies\"", StringComparison.Ordinal))
    {
      return [null];
    }

    var skip = new[] { "bin", "obj" };
    var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
      .Where(f => !Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(skip.Contains))
      .Select(File.ReadAllText)
      .ToList();
    return Parse(files);
  }

  /// <summary>The patterns of every step definition in <paramref name="files"/>; <c>null</c> for one that matches any step.</summary>
  public static IReadOnlyList<Regex?> Parse(IReadOnlyList<string> files)
  {
    var constants = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (var code in files)
    {
      foreach (Match m in Constant().Matches(code))
      {
        if (ReadString(code, m.Index + m.Length, constants) is { } value)
        {
          constants.TryAdd(m.Groups[1].Value, value);
        }
      }
    }

    var patterns = new List<Regex?>();
    foreach (var code in files)
    {
      foreach (Match m in Attribute().Matches(code))
      {
        var after = m.Index + m.Length;
        var rest = code.AsSpan(after).TrimStart();
        if (!rest.StartsWith("("))
        {
          patterns.Add(null); // a method-name binding
          continue;
        }

        var start = code.Length - rest.Length + 1;
        var expression = ReadString(code, start, constants) ?? ReadConstant(code, start, constants);
        var arguments = code.AsSpan(start, Math.Min(200, code.Length - start)).ToString();
        patterns.Add(expression is null ? null : Pattern(expression, arguments));
      }
    }

    return patterns;
  }

  /// <summary>How long one pattern may take on one step; the patterns come from the repository (QUAL-004).</summary>
  private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

  /// <summary>Whether a step definition matches the step's text (without its keyword); one that times out counts as matching.</summary>
  public static bool IsBound(IReadOnlyList<Regex?> patterns, string step) =>
    patterns.Any(p => p is null || Matches(p, step));

  private static bool Matches(Regex pattern, string step)
  {
    try
    {
      return pattern.IsMatch(step);
    }
    catch (RegexMatchTimeoutException)
    {
      return true;
    }
  }

  /// <summary>
  /// Reqnroll's choice and matching: a regular expression is anchored at both ends and matched culture-invariantly;
  /// otherwise a cucumber expression (Reqnroll's <c>CucumberExpressionDetector</c>, <c>RegexFactory</c>).
  /// </summary>
  internal static Regex? Pattern(string expression, string arguments = "")
  {
    var cucumber = arguments.Contains("ExpressionType.CucumberExpression", StringComparison.Ordinal)
      || (!arguments.Contains("ExpressionType.RegularExpression", StringComparison.Ordinal) && IsCucumberExpression(expression));
    try
    {
      if (!cucumber)
      {
        var source = (expression.StartsWith('^') ? "" : "^") + expression + (expression.EndsWith('$') ? "" : "$");
        return new Regex(source, RegexOptions.CultureInvariant, MatchTimeout);
      }

      return Cucumber(expression) is { } regex ? new Regex(regex, RegexOptions.CultureInvariant, MatchTimeout) : null;
    }
    catch (ArgumentException)
    {
      return null; // not a pattern this scan understands; Reqnroll decides
    }
  }

  /// <summary>Reqnroll's <c>CucumberExpressionDetector.IsCucumberExpression</c>.</summary>
  private static bool IsCucumberExpression(string expression) =>
    !(expression.StartsWith('^') || expression.EndsWith('$'))
    && (ParameterPlaceholder().IsMatch(expression) || !(CommonRegex().IsMatch(expression) || ExtendedRegex().IsMatch(expression)));

  /// <summary>A cucumber expression as a regular expression; <c>null</c> when it uses an alternative (<c>a/b</c>).</summary>
  private static string? Cucumber(string expression)
  {
    var regex = new StringBuilder("^");
    for (var i = 0; i < expression.Length; i++)
    {
      var c = expression[i];
      switch (c)
      {
        case '\\' when i + 1 < expression.Length:
          regex.Append(Regex.Escape(expression[++i].ToString()));
          break;
        case '/':
          return null;
        case '{':
          var close = expression.IndexOf('}', i);
          if (close < 0)
          {
            return null;
          }

          regex.Append(expression[(i + 1)..close] switch
          {
            "int" => @"(-?\d+)",
            "word" => @"(\S+)",
            "string" => "(\"[^\"]*\"|'[^']*')",
            _ => "(.*)",
          });
          i = close;
          break;
        case '(':
          regex.Append("(?:");
          break;
        case ')':
          regex.Append(")?");
          break;
        default:
          regex.Append(Regex.Escape(c.ToString()));
          break;
      }
    }

    return regex.Append('$').ToString();
  }

  /// <summary>A constant's value where the argument is its name.</summary>
  private static string? ReadConstant(string code, int start, Dictionary<string, string> constants)
  {
    var name = Identifier().Match(code, SkipSpace(code, start));
    return name.Success && constants.TryGetValue(name.Groups[1].Value, out var value) ? value : null;
  }

  /// <summary>
  /// The C# string literal at <paramref name="start"/>: regular, verbatim (<c>@</c>), interpolated (<c>$</c>) with holes
  /// that name a constant, or raw (<c>"""</c>) on one line; <c>null</c> for anything else, or when <c>+</c> follows.
  /// </summary>
  internal static string? ReadString(string code, int start, IReadOnlyDictionary<string, string> constants)
  {
    var i = SkipSpace(code, start);
    var (verbatim, interpolated) = (false, false);
    while (i < code.Length && code[i] is '@' or '$')
    {
      verbatim |= code[i] == '@';
      interpolated |= code[i] == '$';
      i++;
    }

    if (i >= code.Length || code[i] != '"')
    {
      return null;
    }

    var text = new StringBuilder();
    if (code.AsSpan(i).StartsWith("\"\"\""))
    {
      var end = code.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
      if (end < 0 || interpolated || code.AsSpan(i + 3, end - i - 3).Contains('\n'))
      {
        return null;
      }

      text.Append(code, i + 3, end - i - 3);
      i = end + 3;
    }
    else
    {
      i++;
      while (true)
      {
        if (i >= code.Length)
        {
          return null;
        }

        var c = code[i];
        if (c == '"')
        {
          if (verbatim && i + 1 < code.Length && code[i + 1] == '"')
          {
            text.Append('"');
            i += 2;
            continue;
          }

          i++;
          break;
        }

        if (!verbatim && c == '\\' && i + 1 < code.Length)
        {
          text.Append(code[i + 1] switch { 'n' => '\n', 't' => '\t', 'r' => '\r', '0' => '\0', var e => e });
          i += 2;
          continue;
        }

        if (interpolated && c is '{' or '}')
        {
          if (i + 1 < code.Length && code[i + 1] == c)
          {
            text.Append(c);
            i += 2;
            continue;
          }

          if (c == '}')
          {
            return null;
          }

          var close = code.IndexOf('}', i);
          if (close < 0 || !constants.TryGetValue(code[(i + 1)..close].Trim(), out var value))
          {
            return null;
          }

          text.Append(value);
          i = close + 1;
          continue;
        }

        text.Append(c);
        i++;
      }
    }

    var next = SkipSpace(code, i);
    return next < code.Length && code[next] == '+' ? null : text.ToString();
  }

  private static int SkipSpace(string code, int i)
  {
    while (i < code.Length && char.IsWhiteSpace(code[i]))
    {
      i++;
    }

    return i;
  }

  // An attribute in a list: "[Given(", ", StepDefinition(", "[Reqnroll.Then(", "[WhenAttribute(".
  [GeneratedRegex(@"(?<=[\[,]\s*)(?:global::)?(?:Reqnroll\.)?(?:Given|When|Then|StepDefinition)(?:Attribute)?\b")]
  private static partial Regex Attribute();

  [GeneratedRegex(@"\bconst\s+string\s+(\w+)\s*=")]
  private static partial Regex Constant();

  [GeneratedRegex(@"\G(\w+)\s*[,)]")]
  private static partial Regex Identifier();

  [GeneratedRegex(@"{\w*}")]
  private static partial Regex ParameterPlaceholder();

  [GeneratedRegex(@"(\([^\)]+[\*\+]\)|\.\*)")]
  private static partial Regex CommonRegex();

  [GeneratedRegex(@"(\\\.|\\d\+)")]
  private static partial Regex ExtendedRegex();
}
