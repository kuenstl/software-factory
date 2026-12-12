using System.Globalization;
using System.Text.Json;
using Factory.Executors.Copilot;

namespace Factory.Executors.Claude;

/// <summary>What a tool call returned: the text Claude reads and whether it is an error.</summary>
public sealed record ToolOutcome(string Text, bool IsError)
{
  public static ToolOutcome Error(string text) => new(text, true);
}

/// <summary>
/// The tools the Claude runtime offers (ADR-0039). Claude asks, the runtime maps the call onto a
/// <see cref="ToolRequest"/> for the policy (<see cref="ToRequest"/>) and runs it here only when the
/// policy allowed it (<see cref="RunAsync"/>). The input is the model's: every field is checked.
/// Shell commands run without a shell and with the orchestrator's secrets removed (QUAL-001).
/// </summary>
internal static class ClaudeTools
{
  public const string ReadFile = "read_file";
  public const string ListDirectory = "list_directory";
  public const string WriteFile = "write_file";
  public const string EditFile = "edit_file";
  public const string RunCommand = "run_command";

  /// <summary>The most characters a read or a command returns to Claude at once.</summary>
  internal const int MaxOutput = 60_000;

  /// <summary>The tool names with their description and JSON schema properties, required first.</summary>
  public static readonly IReadOnlyList<(string Name, string Description, (string Name, string Type, string Description, bool Required)[] Fields)> Definitions =
  [
    (ReadFile, "Read a text file of the repository. Paths are relative to the repository root. Long files come in parts: pass start_line to read further.",
      [("path", "string", "File path relative to the repository root", true), ("start_line", "integer", "First line to return, counted from 1", false)]),
    (ListDirectory, "List the files and folders in a folder of the repository.",
      [("path", "string", "Folder path relative to the repository root; \".\" is the root", true)]),
    (WriteFile, "Create a file or replace its whole content.",
      [("path", "string", "File path relative to the repository root", true), ("content", "string", "The complete new content", true)]),
    (EditFile, "Replace one exact piece of text in a file. old_text must occur exactly once; include enough surrounding lines to make it unique.",
      [("path", "string", "File path relative to the repository root", true), ("old_text", "string", "The exact text to replace", true), ("new_text", "string", "The replacement", true)]),
    (RunCommand, "Run one command in the repository root, e.g. a build or the tests. One program with its arguments, quoted as in a POSIX shell; a program path such as ./build.sh is relative to the repository root. No pipes, redirection, chaining or substitution, and no network. Returns the exit code and the output.",
      [("command", "string", "The command line, e.g. \"dotnet test\"", true)]),
  ];

  /// <summary>The policy's view of a call, or the reason it cannot even be asked.</summary>
  public static (ToolRequest? Request, string? Problem) ToRequest(string name, IReadOnlyDictionary<string, JsonElement> input)
  {
    switch (name)
    {
      case ReadFile:
      case ListDirectory:
        return Text(input, "path") is { } read ? (new ToolRequest(ToolKind.Read, name, Path: read), null) : (null, "path is required");
      case WriteFile:
      case EditFile:
        return Text(input, "path") is { } write ? (new ToolRequest(ToolKind.Write, name, Path: write), null) : (null, "path is required");
      case RunCommand:
        return Text(input, "command") is { } command ? ShellRequest(name, command) : (null, "command is required");
      default:
        // Still asked, so the policy denies it and the trajectory records it.
        return (new ToolRequest(ToolKind.Other, name), null);
    }
  }

  // The policy decides on the words that will run, not on the text Claude sent: quotes and
  // backslashes are resolved first, so "'git' push" is decided as "git push".
  private static (ToolRequest?, string?) ShellRequest(string name, string command)
  {
    try
    {
      return (new ToolRequest(ToolKind.Shell, name, Command: CommandLine.Canonical(CommandLine.Split(command))), null);
    }
    catch (ArgumentException e)
    {
      return (null, e.Message);
    }
  }

  /// <summary>Runs a call the policy allowed.</summary>
  public static async Task<ToolOutcome> RunAsync(string workspace, string name, IReadOnlyDictionary<string, JsonElement> input, TimeSpan commandTimeout, CancellationToken ct)
  {
    try
    {
      return name switch
      {
        ReadFile => await ReadAsync(Resolve(workspace, input), Number(input, "start_line") ?? 1, ct),
        ListDirectory => List(workspace, Resolve(workspace, input)),
        WriteFile => await WriteAsync(Resolve(workspace, input), Text(input, "content") ?? throw new ArgumentException("content is required"), ct),
        EditFile => await EditAsync(Resolve(workspace, input), input, ct),
        RunCommand => await RunCommandAsync(workspace, Text(input, "command")!, commandTimeout, ct),
        _ => ToolOutcome.Error($"unknown tool {name}"),
      };
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException)
    {
      return ToolOutcome.Error(e.Message);
    }
  }

  private static string Resolve(string workspace, IReadOnlyDictionary<string, JsonElement> input) =>
    Path.GetFullPath(Text(input, "path")!, workspace);

  private static async Task<ToolOutcome> ReadAsync(string path, int startLine, CancellationToken ct)
  {
    if (!File.Exists(path))
    {
      return ToolOutcome.Error($"no file at {path}");
    }

    var lines = (await File.ReadAllTextAsync(path, ct)).Split('\n');
    if (startLine < 1 || startLine > Math.Max(1, lines.Length))
    {
      return ToolOutcome.Error($"start_line must be between 1 and {lines.Length}");
    }

    var text = new System.Text.StringBuilder();
    var line = startLine;
    // The first line always comes, cut to the limit, so every read moves on.
    for (; line <= lines.Length && (line == startLine || text.Length + lines[line - 1].Length < MaxOutput); line++)
    {
      var current = lines[line - 1];
      text.Append(current.Length <= MaxOutput ? current : current[..MaxOutput] + " [line shortened]");
      if (line < lines.Length)
      {
        text.Append('\n');
      }
    }

    if (line <= lines.Length)
    {
      text.Append(CultureInfo.InvariantCulture, $"\n[lines {startLine} to {line - 1} of {lines.Length}; read on with start_line {line}]");
    }

    return new ToolOutcome(text.ToString(), false);
  }

  private static ToolOutcome List(string workspace, string path)
  {
    if (!Directory.Exists(path))
    {
      return ToolOutcome.Error($"no folder at {path}");
    }

    var entries = Directory.EnumerateFileSystemEntries(path)
      .Select(e => Path.GetRelativePath(workspace, e).Replace('\\', '/') + (Directory.Exists(e) ? "/" : ""))
      .Where(e => e != ".git/")
      .Order(StringComparer.Ordinal);
    return new ToolOutcome(string.Join('\n', entries), false);
  }

  private static async Task<ToolOutcome> WriteAsync(string path, string content, CancellationToken ct)
  {
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    await File.WriteAllTextAsync(path, content, ct);
    return new ToolOutcome($"wrote {content.Length} characters", false);
  }

  private static async Task<ToolOutcome> EditAsync(string path, IReadOnlyDictionary<string, JsonElement> input, CancellationToken ct)
  {
    var oldText = Text(input, "old_text");
    var newText = Text(input, "new_text");
    if (string.IsNullOrEmpty(oldText) || newText is null)
    {
      return ToolOutcome.Error("old_text and new_text are required");
    }

    if (!File.Exists(path))
    {
      return ToolOutcome.Error($"no file at {path}");
    }

    var content = await File.ReadAllTextAsync(path, ct);
    var first = content.IndexOf(oldText, StringComparison.Ordinal);
    if (first < 0)
    {
      return ToolOutcome.Error("old_text does not occur in the file");
    }

    if (content.IndexOf(oldText, first + 1, StringComparison.Ordinal) >= 0)
    {
      return ToolOutcome.Error("old_text occurs more than once; include more surrounding text");
    }

    await File.WriteAllTextAsync(path, string.Concat(content.AsSpan(0, first), newText, content.AsSpan(first + oldText.Length)), ct);
    return new ToolOutcome("replaced", false);
  }

  private static async Task<ToolOutcome> RunCommandAsync(string workspace, string command, TimeSpan timeout, CancellationToken ct)
  {
    // The same split the policy decided on (ShellRequest).
    var words = CommandLine.Split(command);
    var result = await ProcessRunner.RunAsync(workspace, CommandLine.Program(workspace, words[0]), words.Skip(1), timeout, ct);
    var output = result.Output.Length <= MaxOutput ? result.Output : "[output shortened to its end]\n" + result.Output[^MaxOutput..];
    var status = result.TimedOut ? $"stopped after {timeout}" : $"exit code {result.ExitCode}";
    return new ToolOutcome($"{status}\n{output}", result.TimedOut || result.ExitCode != 0);
  }

  private static string? Text(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

  private static int? Number(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
