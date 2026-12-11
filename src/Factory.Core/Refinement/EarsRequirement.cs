using System.Text.RegularExpressions;

namespace Factory.Core.Refinement;

/// <summary>The EARS pattern of a rule (REQ-038), recognised by the sentence's first word.</summary>
public enum EarsPattern
{
  /// <summary>"The … shall …": always holds.</summary>
  Ubiquitous,

  /// <summary>"When …, the … shall …": on an event.</summary>
  EventDriven,

  /// <summary>"While …, the … shall …": in a state.</summary>
  StateDriven,

  /// <summary>"If …, then the … shall …": on an error or unwanted situation.</summary>
  Unwanted,

  /// <summary>"Where …, the … shall …": for an optional feature.</summary>
  Optional,

  /// <summary>A While clause together with a When clause.</summary>
  Complex,
}

/// <summary>A rule's EARS sentence and its pattern.</summary>
public sealed record EarsRule(EarsPattern Pattern, string Sentence);

/// <summary>A rule line of the rules step: its name and its EARS sentence.</summary>
public sealed record RuleLine(string Name, EarsRule Rule);

/// <summary>
/// Recognises EARS requirements (Easy Approach to Requirements Syntax, Mavin et al.; REQ-038, ADR-0052).
/// Deliberately shallow: the first word gives the pattern and "shall" must follow some text. Pure.
/// </summary>
public static partial class EarsRequirement
{
  public const string Hint =
      "A rule reads \"<name>: <EARS sentence>\", e.g. \"Night setback: While it is night, the thermostat shall lower the target by 3 °C\". " +
      "The sentence starts with The, When, While, If … then or Where and says what the system shall do.";

  /// <summary>Parses an EARS sentence; <c>null</c> when it has no "shall" or does not fit a pattern.</summary>
  public static EarsRule? Parse(string sentence)
  {
    var text = sentence.Trim();
    var shall = Shall().Match(text);
    if (!shall.Success || text[(shall.Index + shall.Length)..].Trim(' ', '.', ',').Length == 0)
    {
      return null;
    }

    var before = text[..shall.Index];
    var first = FirstWord().Match(before).Value.ToLowerInvariant();
    EarsPattern? pattern = first switch
    {
      "while" when Word("when").IsMatch(before[5..]) => EarsPattern.Complex,
      "while" => EarsPattern.StateDriven,
      "when" => EarsPattern.EventDriven,
      "where" => EarsPattern.Optional,
      "if" when Word("then").IsMatch(before) => EarsPattern.Unwanted,
      "if" => null,
      _ => EarsPattern.Ubiquitous,
    };

    // A condition needs words between its keyword and the system ("When X, the system"); a ubiquitous rule needs a system.
    var minimum = pattern == EarsPattern.Ubiquitous ? 1 : 4;
    return pattern is { } found && Words().Matches(before).Count >= minimum ? new EarsRule(found, text) : null;
  }

  /// <summary>Parses "&lt;name&gt;: &lt;EARS sentence&gt;"; <c>null</c> when the name or the sentence is missing or not EARS.</summary>
  public static RuleLine? ParseRuleLine(string line)
  {
    var at = line.IndexOf(": ", StringComparison.Ordinal);
    if (at <= 0)
    {
      return null;
    }

    var name = line[..at].Trim();
    var rule = Parse(line[(at + 2)..]);
    return name.Length > 0 && rule is not null ? new RuleLine(name, rule) : null;
  }

  /// <summary>The pattern's name as people say it, e.g. "event-driven".</summary>
  public static string Label(EarsPattern pattern) => pattern switch
  {
    EarsPattern.Ubiquitous => "ubiquitous",
    EarsPattern.EventDriven => "event-driven",
    EarsPattern.StateDriven => "state-driven",
    EarsPattern.Unwanted => "unwanted behaviour",
    EarsPattern.Optional => "optional feature",
    _ => "complex",
  };

  private static Regex Word(string word) => new($@"\b{word}\b", RegexOptions.IgnoreCase);

  [GeneratedRegex(@"\bshall\b", RegexOptions.IgnoreCase)]
  private static partial Regex Shall();

  [GeneratedRegex(@"^\s*\w+")]
  private static partial Regex FirstWord();

  [GeneratedRegex(@"[\p{L}\p{N}]+")]
  private static partial Regex Words();
}
