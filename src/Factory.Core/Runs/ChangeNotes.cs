using Factory.Core.Execution;
using Factory.Core.Guard;

namespace Factory.Core.Runs;

/// <summary>
/// The agent's reasons per changed file that the factory keeps (REQ-4gb8 AC2): only for files the patch
/// changes, one per file, each cut to <see cref="MaxLength"/> characters, at most <see cref="MaxNotes"/>.
/// </summary>
public static class ChangeNotes
{
  /// <summary>The longest reason kept, in characters.</summary>
  public const int MaxLength = 500;

  /// <summary>The most notes kept for one run.</summary>
  public const int MaxNotes = 200;

  /// <summary>The notes of <paramref name="notes"/> about a path <paramref name="patch"/> adds, changes, deletes or renames, in patch order.</summary>
  public static List<ChangeNote> Of(string patch, IReadOnlyList<ChangeNote> notes)
  {
    var byPath = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (var note in notes)
    {
      var why = note.Why.Trim();
      if (why.Length > 0)
      {
        byPath.TryAdd(note.Path.Trim(), why.Length <= MaxLength ? why : why[..(MaxLength - 1)].TrimEnd() + "…");
      }
    }

    return UnifiedDiff.Parse(patch)
      .SelectMany(f => new[] { f.NewPath, f.OldPath })
      .OfType<string>()
      .Distinct(StringComparer.Ordinal)
      .Where(byPath.ContainsKey)
      .Select(path => new ChangeNote(path, byPath[path]))
      .Take(MaxNotes)
      .ToList();
  }
}
