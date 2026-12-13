namespace Factory.Executors.Copilot;

/// <summary>
/// Says in a few words what a tool use does, for the chat to show while the agent works
/// (REQ-002 AC29, ADR-0082): "Reading src/Thermostat.cs", "Searching the code".
/// </summary>
public static class ToolActivity
{
  /// <summary>What <paramref name="request"/> does; <c>null</c> for a request worth no line.</summary>
  /// <param name="workspace">The folder the agent works in; a path inside it is shown relative to it.</param>
  public static string? Describe(ToolRequest request, string workspace) => request.Kind switch
  {
    ToolKind.Read => request.Name switch
    {
      "Grep" or "grep" or "search" => "Searching the code",
      "Glob" or "glob" => "Looking for files",
      "LS" or "list_directory" => $"Looking at {Shown(request.Path, workspace)}",
      _ => $"Reading {Shown(request.Path, workspace)}",
    },
    ToolKind.Shell => "Running a command",
    _ => null,
  };

  /// <summary>
  /// A path as the trajectory records it (REQ-006 AC12): relative to the workspace with forward slashes, <c>.</c> for
  /// its root, so the reader sees the repository's own paths; a path outside the workspace stays as the agent gave it.
  /// </summary>
  public static string? Relative(string? path, string workspace)
  {
    if (string.IsNullOrWhiteSpace(path))
    {
      return path;
    }

    var root = Path.GetFullPath(workspace);
    var relative = Path.GetRelativePath(root, Path.GetFullPath(path, root));
    return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative.Replace('\\', '/');
  }

  /// <summary>
  /// The path relative to the workspace with forward slashes; the repository itself for its root;
  /// only the file name for a path outside it.
  /// </summary>
  internal static string Shown(string? path, string workspace)
  {
    if (string.IsNullOrWhiteSpace(path))
    {
      return "the repository";
    }

    var root = Path.GetFullPath(workspace);
    var relative = Path.GetRelativePath(root, Path.GetFullPath(path, root));
    if (relative == ".")
    {
      return "the repository";
    }

    return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
      ? Path.GetFileName(path.TrimEnd('/', '\\'))
      : relative.Replace('\\', '/');
  }
}
