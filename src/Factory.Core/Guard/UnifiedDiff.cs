using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Factory.Core.Guard;

/// <summary>One file of a unified diff: its paths and its added and removed lines.</summary>
/// <param name="OldPath">Path before, or <c>null</c> for a new file.</param>
/// <param name="NewPath">Path after, or <c>null</c> for a deleted file.</param>
/// <param name="Binary">Git wrote the change as a binary patch, so no lines can be checked.</param>
/// <param name="Modes">Every file mode named in the header (<c>new file mode</c>, <c>new mode</c>, ...), e.g. <c>120000</c> for a symbolic link.</param>
public sealed record DiffFile(string? OldPath, string? NewPath, IReadOnlyList<string> Added, IReadOnlyList<string> Removed, bool Binary = false, IReadOnlyList<string>? Modes = null)
{
  /// <summary>The path to judge the file by.</summary>
  public string Path => NewPath ?? OldPath ?? "";

  public bool IsDeleted => NewPath is null;

  /// <summary>Old and new path differ: git renamed (or copied) the file.</summary>
  public bool IsRenamed => OldPath is not null && NewPath is not null && OldPath != NewPath;
}

/// <summary>A parsed diff and every line the parser did not understand (REQ-012 AC8).</summary>
public sealed record ParsedDiff(IReadOnlyList<DiffFile> Files, IReadOnlyList<string> Problems);

/// <summary>
/// Reads <c>git diff</c> output into files with added and removed lines. Strict: anything
/// that is not part of a <c>diff --git</c> section, or lies outside the line counts of a
/// hunk, is a problem, because <c>git apply</c> could still apply it (a plain unified diff
/// without a git header, for example) and the patch guard would not have seen it.
/// </summary>
public static partial class UnifiedDiff
{
  /// <summary>
  /// The paths of the test files <paramref name="patch"/> adds or changes (<see cref="PatchGuard.IsTestFile"/>), old and
  /// new path of a rename; for <c>git apply --include</c> on the base commit (REQ-022 AC10). Deleted files are left out.
  /// </summary>
  public static IReadOnlyList<string> TestFiles(string patch) =>
    Parse(patch).Where(f => !f.IsDeleted && PatchGuard.IsTestFile(f.Path))
      .SelectMany(f => new[] { f.OldPath, f.NewPath })
      .OfType<string>()
      .Distinct(StringComparer.Ordinal)
      .ToList();

  /// <summary>
  /// The C# source files <paramref name="patch"/> adds or changes, new path of a rename, without test files
  /// (<see cref="PatchGuard.IsTestFile"/>): what mutation testing mutates (REQ-bgg8 AC1). Deleted files are left out.
  /// </summary>
  public static IReadOnlyList<string> SourceFiles(string patch) =>
    Parse(patch).Where(f => !f.IsDeleted && !f.Binary && f.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !PatchGuard.IsTestFile(f.Path))
      .Select(f => f.Path)
      .Distinct(StringComparer.Ordinal)
      .ToList();

  /// <summary>The files of <paramref name="patch"/>; see <see cref="Read"/> for the problems.</summary>
  public static IReadOnlyList<DiffFile> Parse(string patch) => Read(patch).Files;

  public static ParsedDiff Read(string patch)
  {
    var files = new List<DiffFile>();
    var problems = new List<string>();
    string? oldPath = null, newPath = null;
    List<string>? added = null, removed = null, modes = null;
    var binary = false;
    int oldLeft = 0, newLeft = 0; // lines still expected in the current hunk
    var lineNumber = 0;

    void Flush()
    {
      if (added is not null)
      {
        files.Add(new DiffFile(oldPath, newPath, added, removed!, binary, modes));
      }
    }

    void Problem(string line) => problems.Add($"line {lineNumber} is not part of a git diff the guard can check: {Shorten(line)}");

    foreach (var line in patch.Replace("\r", "").Split('\n'))
    {
      lineNumber++;
      if (oldLeft > 0 || newLeft > 0)
      {
        // Inside a hunk every line is content, whatever it looks like ("--- x" is a removed "-- x").
        var kind = line.Length == 0 ? ' ' : line[0];
        switch (kind)
        {
          case '+':
            added!.Add(line[1..]);
            newLeft--;
            break;
          case '-':
            removed!.Add(line[1..]);
            oldLeft--;
            break;
          case ' ':
            oldLeft--;
            newLeft--;
            break;
          case '\\':
            break; // "\ No newline at end of file"
          default:
            Problem(line);
            oldLeft = newLeft = 0;
            break;
        }

        if (oldLeft < 0 || newLeft < 0)
        {
          problems.Add($"line {lineNumber}: the hunk has more lines than its header says");
          oldLeft = newLeft = 0;
        }

        continue;
      }

      if (line.StartsWith("diff --git ", StringComparison.Ordinal))
      {
        Flush();
        (oldPath, newPath) = HeaderPaths(line["diff --git ".Length..]);
        added = [];
        removed = [];
        modes = [];
        binary = false;
      }
      else if (line.Length == 0 || line.StartsWith('\\'))
      {
        // the empty string after the last newline, or a "\ No newline" after a hunk
      }
      else if (added is null)
      {
        Problem(line); // e.g. a plain "--- a/x" / "+++ b/x" diff that git apply would apply
      }
      else if (binary)
      {
        // the body of a binary patch (literal/delta lines); the file is rejected as binary anyway
      }
      else if (line.StartsWith("--- ", StringComparison.Ordinal))
      {
        oldPath = line[4..] == "/dev/null" ? null : Strip(line[4..]);
      }
      else if (line.StartsWith("+++ ", StringComparison.Ordinal))
      {
        newPath = line[4..] == "/dev/null" ? null : Strip(line[4..]);
      }
      else if (line.StartsWith("rename from ", StringComparison.Ordinal) || line.StartsWith("copy from ", StringComparison.Ordinal))
      {
        oldPath = Unquote(line[(line.IndexOf(" from ", StringComparison.Ordinal) + 6)..]);
      }
      else if (line.StartsWith("rename to ", StringComparison.Ordinal) || line.StartsWith("copy to ", StringComparison.Ordinal))
      {
        newPath = Unquote(line[(line.IndexOf(" to ", StringComparison.Ordinal) + 4)..]);
      }
      else if (line.StartsWith("deleted file mode ", StringComparison.Ordinal))
      {
        newPath = null;
        modes!.Add(line["deleted file mode ".Length..].Trim());
      }
      else if (line.StartsWith("new file mode ", StringComparison.Ordinal))
      {
        oldPath = null;
        modes!.Add(line["new file mode ".Length..].Trim());
      }
      else if (line.StartsWith("old mode ", StringComparison.Ordinal) || line.StartsWith("new mode ", StringComparison.Ordinal))
      {
        modes!.Add(line[9..].Trim());
      }
      else if (line.StartsWith("index ", StringComparison.Ordinal))
      {
        var parts = line.Split(' ');
        if (parts.Length > 2)
        {
          modes!.Add(parts[2]);
        }
      }
      else if (line.StartsWith("similarity index ", StringComparison.Ordinal) || line.StartsWith("dissimilarity index ", StringComparison.Ordinal))
      {
      }
      else if (line == "GIT binary patch" || line.StartsWith("Binary files ", StringComparison.Ordinal))
      {
        binary = true;
      }
      else if (HunkHeader().Match(line) is { Success: true } hunk)
      {
        oldLeft = hunk.Groups["old"].Success ? int.Parse(hunk.Groups["old"].Value, CultureInfo.InvariantCulture) : 1;
        newLeft = hunk.Groups["new"].Success ? int.Parse(hunk.Groups["new"].Value, CultureInfo.InvariantCulture) : 1;
      }
      else
      {
        Problem(line);
      }
    }

    if (oldLeft > 0 || newLeft > 0)
    {
      problems.Add("the last hunk has fewer lines than its header says");
    }

    Flush();
    return new ParsedDiff(files, problems);
  }

  // "a/x b/x" for unquoted paths; the ---/+++ and rename lines that follow override these.
  internal static (string? Old, string? New) HeaderPaths(string rest)
  {
    if (rest.StartsWith('"'))
    {
      var end = ClosingQuote(rest);
      var first = Strip(rest[..(end + 1)]);
      return (first, Strip(rest[(end + 1)..].Trim()));
    }

    var middle = rest.IndexOf(" b/", StringComparison.Ordinal);
    if (middle < 0)
    {
      middle = rest.IndexOf(" \"b/", StringComparison.Ordinal);
    }

    return middle < 0 ? (Strip(rest), Strip(rest)) : (Strip(rest[..middle]), Strip(rest[(middle + 1)..]));
  }

  private static int ClosingQuote(string text)
  {
    for (var i = 1; i < text.Length; i++)
    {
      if (text[i] == '\\')
      {
        i++;
      }
      else if (text[i] == '"')
      {
        return i;
      }
    }

    return text.Length - 1;
  }

  /// <summary>A <c>---</c>/<c>+++</c> path without git's quoting and its <c>a/</c> or <c>b/</c> prefix.</summary>
  internal static string Strip(string path)
  {
    var plain = Unquote(path);
    return plain.StartsWith("a/", StringComparison.Ordinal) || plain.StartsWith("b/", StringComparison.Ordinal) ? plain[2..] : plain;
  }

  /// <summary>Undoes git's C-style quoting of paths with unusual characters (<c>"a/caf\303\251.md"</c>).</summary>
  internal static string Unquote(string path)
  {
    if (path.Length < 2 || path[0] != '"' || path[^1] != '"')
    {
      return path;
    }

    var bytes = new List<byte>();
    var body = path[1..^1];
    for (var i = 0; i < body.Length; i++)
    {
      if (body[i] != '\\' || i + 1 == body.Length)
      {
        bytes.AddRange(Encoding.UTF8.GetBytes(body[i].ToString()));
        continue;
      }

      var next = body[++i];
      if (next is >= '0' and <= '7' && i + 2 < body.Length)
      {
        bytes.Add(Convert.ToByte(body.Substring(i, 3), 8));
        i += 2;
        continue;
      }

      bytes.Add(next switch
      {
        'n' => (byte)'\n',
        't' => (byte)'\t',
        'r' => (byte)'\r',
        'a' => 7,
        'b' => 8,
        'f' => 12,
        'v' => 11,
        _ => (byte)next,
      });
    }

    return Encoding.UTF8.GetString(bytes.ToArray());
  }

  private static string Shorten(string line) => line.Length <= 80 ? line : line[..80] + "…";

  [GeneratedRegex(@"^@@ -\d{1,9}(?:,(?<old>\d{1,9}))? \+\d{1,9}(?:,(?<new>\d{1,9}))? @@")]
  private static partial Regex HunkHeader();
}
