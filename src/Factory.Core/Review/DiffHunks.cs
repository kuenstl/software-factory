using System.Globalization;
using System.Text.RegularExpressions;
using Factory.Core.Ports;

namespace Factory.Core.Review;

/// <summary>One line of a hunk: <c>' '</c> context, <c>'+'</c> added, <c>'-'</c> removed, with its line numbers.</summary>
public sealed record DiffLine(char Kind, string Text, int? OldLine, int? NewLine);

/// <summary>One hunk of a unified diff (REQ-007 AC1).</summary>
/// <param name="Header">The text after the second <c>@@</c>, e.g. <c>public sealed class Thermostat</c>.</param>
public sealed record DiffHunk(string FilePath, string Header, int OldStart, int NewStart, IReadOnlyList<DiffLine> Lines)
{
  public int ChangedLines => Lines.Count(l => l.Kind != ' ');

  /// <summary>The first and last line of the new file the hunk touches; for a pure removal, the line after it.</summary>
  public (int From, int To) ChangedNewLines
  {
    get
    {
      var numbered = Lines.Select((l, i) => (l, i)).Where(x => x.l.Kind != ' ').ToList();
      // A hunk that only removes lines up to the end of the file (or the whole file) has no new line: use its start.
      int NewAt(int index) =>
        Lines.Skip(index).Select(l => l.NewLine).FirstOrDefault(n => n is not null)
        ?? Lines.LastOrDefault(l => l.NewLine is not null)?.NewLine
        ?? Math.Max(1, NewStart);
      return numbered.Count == 0 ? (NewStart, NewStart) : (NewAt(numbered[0].i), NewAt(numbered[^1].i));
    }
  }

  /// <summary>The hunk as diff text, header included.</summary>
  public string Text =>
    $"@@ -{OldStart} +{NewStart} @@ {Header}".TrimEnd() + "\n" + string.Join('\n', Lines.Select(l => l.Kind + l.Text));
}

/// <summary>Splits <c>git diff</c> output into hunks. Pure.</summary>
public static partial class DiffHunks
{
  /// <summary>
  /// The anchor of a line comment on <paramref name="line"/> of the new version of <paramref name="path"/>:
  /// an added or a context line the diff shows, or <c>null</c> when the diff does not show that line
  /// (REQ-007 AC12), e.g. a line between two hunks.
  /// </summary>
  public static CommentAnchor? AnchorOf(IReadOnlyList<DiffHunk> hunks, string path, int line)
  {
    var shown = hunks.Where(h => h.FilePath == path).SelectMany(h => h.Lines).FirstOrDefault(l => l.NewLine == line);
    return shown?.Kind switch
    {
      '+' => new CommentAnchor(path, line, CommentLineKind.Added),
      ' ' => new CommentAnchor(path, line, CommentLineKind.Context),
      _ => null,
    };
  }

  public static IReadOnlyList<DiffHunk> Parse(string diff)
  {
    var hunks = new List<DiffHunk>();
    string? path = null;
    List<DiffLine>? lines = null;
    var (oldStart, newStart, header) = (0, 0, "");
    int oldLine = 0, newLine = 0;

    void Flush()
    {
      if (lines is { Count: > 0 } && path is not null)
      {
        hunks.Add(new DiffHunk(path, header, oldStart, newStart, lines));
      }

      lines = null;
    }

    foreach (var line in diff.Replace("\r", "").Split('\n'))
    {
      if (line.StartsWith("diff --git ", StringComparison.Ordinal))
      {
        Flush();
        // The guard's reading of the header: quoted paths and paths with spaces (ADR-0018).
        path = Guard.UnifiedDiff.HeaderPaths(line["diff --git ".Length..]).New;
      }
      else if (line.StartsWith("+++ ", StringComparison.Ordinal) && lines is null)
      {
        var target = line[4..].TrimEnd('\t', ' ');
        path = target == "/dev/null" ? path : Guard.UnifiedDiff.Strip(target);
      }
      else if (line.StartsWith("--- ", StringComparison.Ordinal) && lines is null)
      {
        continue;
      }
      else if (HunkHeader().Match(line) is { Success: true } m)
      {
        Flush();
        oldStart = oldLine = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        newStart = newLine = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        header = m.Groups[3].Value.Trim();
        lines = [];
      }
      else if (lines is not null && line.Length > 0 && line[0] is ' ' or '+' or '-')
      {
        lines.Add(line[0] switch
        {
          '+' => new DiffLine('+', line[1..], null, newLine++),
          '-' => new DiffLine('-', line[1..], oldLine++, null),
          _ => new DiffLine(' ', line[1..], oldLine++, newLine++),
        });
      }
      else if (lines is not null && line.StartsWith('\\'))
      {
        continue; // "\ No newline at end of file"
      }
    }

    Flush();
    return hunks;
  }

  [GeneratedRegex(@"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@(.*)$")]
  private static partial Regex HunkHeader();
}
