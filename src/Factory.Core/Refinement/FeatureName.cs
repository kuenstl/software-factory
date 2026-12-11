using System.Text.RegularExpressions;

namespace Factory.Core.Refinement;

/// <summary>
/// The name of a new feature (REQ-037 AC14, ADR-0056). The developer types none: the agent proposes one
/// once the idea is accepted, and this names it from the idea when the agent's is unusable.
/// </summary>
public static partial class FeatureName
{
  /// <summary>The longest name Jira takes as an issue summary.</summary>
  public const int MaxLength = 255;

  /// <summary>The most words a name made from the idea has.</summary>
  public const int MaxWords = 8;

  /// <summary>The longest name made from the idea.</summary>
  public const int MaxDerivedLength = 80;

  /// <summary>
  /// The agent's proposal, trimmed, or <c>null</c> when it is empty, longer than
  /// <see cref="MaxLength"/> or holds control characters (a line break included).
  /// </summary>
  public static string? Clean(string? name)
  {
    var trimmed = (name ?? "").Trim();
    return trimmed.Length == 0 || trimmed.Length > MaxLength || trimmed.Any(char.IsControl) ? null : trimmed;
  }

  /// <summary>
  /// A name made from the idea: its first sentence, without the full stop, upper case first, at most
  /// <see cref="MaxWords"/> words and <see cref="MaxDerivedLength"/> characters, cut at a word boundary
  /// and without a trailing word such as "the" or "while".
  /// "New feature" when the idea has no words.
  /// </summary>
  public static string From(string idea)
  {
    var line = idea.Trim().Split('\n')[0].Trim();
    var end = SentenceEnd().Match(line);
    var sentence = (end.Success ? line[..end.Index] : line).Trim();
    var words = sentence.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(w => !w.Any(char.IsControl)).ToList();
    var name = "";
    foreach (var word in words.Take(MaxWords))
    {
      var next = name.Length == 0 ? word : $"{name} {word}";
      if (next.Length > MaxDerivedLength)
      {
        break;
      }

      name = next;
    }

    // One word longer than the limit is cut, not dropped.
    if (name.Length == 0 && words.Count > 0)
    {
      name = words[0][..Math.Min(words[0].Length, MaxDerivedLength)];
    }

    name = DanglingEnd(name.TrimEnd(',', ';', ':', '-'));
    return name.Length == 0 ? "New feature" : char.ToUpperInvariant(name[0]) + name[1..];
  }

  // A name cut mid-sentence does not end on a word that leads somewhere: "… while the residents are" loses "are".
  private static string DanglingEnd(string name)
  {
    var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    while (words.Count > 1 && Dangling.Contains(words[^1].TrimEnd(',', ';', ':', '-')))
    {
      words.RemoveAt(words.Count - 1);
    }

    return string.Join(' ', words).TrimEnd(',', ';', ':', '-');
  }

  private static readonly HashSet<string> Dangling = new(StringComparer.OrdinalIgnoreCase)
  {
    "a", "an", "the", "and", "or", "but", "of", "to", "for", "with", "on", "in", "at", "by", "from", "so",
    "when", "while", "if", "that", "which", "is", "are", "be", "can", "will", "should", "must",
  };

  // A full stop, "!" or "?" that ends a sentence: followed by a space or the end, so "1.5 °C" stays whole.
  [GeneratedRegex(@"(?<!\b(?:e\.g|i\.e|etc|vs))[.!?](?=\s|$)", RegexOptions.IgnoreCase)]
  private static partial Regex SentenceEnd();
}
