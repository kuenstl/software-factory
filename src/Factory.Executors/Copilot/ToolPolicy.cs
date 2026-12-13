using System.Text.RegularExpressions;
using Factory.Core.Bundles;
using Factory.Core.Guard;

namespace Factory.Executors.Copilot;

/// <summary>What an agent asks to do, in the runtime-independent shape the policy decides on.</summary>
public enum ToolKind
{
  Read,
  Write,
  Shell,
  Url,
  Mcp,
  Other,
}

/// <param name="Name">The runtime's own name for the request, for the trajectory (e.g. <c>shell</c>, <c>write</c>).</param>
/// <param name="Command">Full command text for <see cref="ToolKind.Shell"/>.</param>
/// <param name="Path">File or folder for <see cref="ToolKind.Read"/> and <see cref="ToolKind.Write"/>; relative to the workspace or absolute.</param>
/// <param name="Urls">URLs the request may contact.</param>
/// <param name="Pattern">What a search looks for (a glob or a regular expression), for the trajectory only; the policy does not decide on it.</param>
public sealed record ToolRequest(ToolKind Kind, string Name, string? Command = null, string? Path = null, IReadOnlyList<string>? Urls = null, string? Pattern = null);

public sealed record ToolDecision(bool Allowed, string Reason)
{
  public static ToolDecision Allow(string reason) => new(true, reason);

  public static ToolDecision Deny(string reason) => new(false, reason);
}

/// <summary>
/// Decides every tool request of one run (REQ-014 AC6, QUAL-001, QUAL-004).
/// Pure: the executor feeds it the SDK's permission requests. Anything not
/// explicitly allowed is denied, and the hard rules below hold whatever the
/// run type allows.
/// </summary>
public sealed partial class ToolPolicy
{
  /// <summary>The folder inside the workspace that holds the bundle and the run report.</summary>
  public const string FactoryFolder = ".factory";

  /// <summary>Commands that reach the network; always denied, here and on TeamCity agents.</summary>
  internal static readonly string[] NetworkCommands =
    ["curl", "wget", "ssh", "scp", "sftp", "nc", "ncat", "netcat", "telnet", "ftp", "rsync", "invoke-webrequest", "invoke-restmethod", "iwr", "irm", "gh"];

  private readonly string _workspace;
  private readonly IReadOnlyList<string> _allowed;
  private readonly IReadOnlyList<string> _denied;
  private readonly IReadOnlyList<string> _protectedPaths;
  private readonly bool _reportOnly;

  public ToolPolicy(string workspace, RunManifest manifest)
  {
    _workspace = System.IO.Path.GetFullPath(workspace).TrimEnd(System.IO.Path.DirectorySeparatorChar);
    _allowed = manifest.AllowedTools;
    _denied = manifest.DeniedTools;
    _protectedPaths = manifest.ProtectedPaths.Select(p => p.Replace('\\', '/')).ToList();
    _reportOnly = manifest.ReportOnly;
  }

  /// <summary>
  /// The kinds of request this policy can allow at all: read, write and shell, each when the run type
  /// allows it and does not deny it outright. A runtime offers the agent no tool of the other kinds.
  /// A report-only run always gets write, for its run report and nothing else (REQ-024 AC2).
  /// </summary>
  public IReadOnlySet<ToolKind> Kinds
  {
    get
    {
      var kinds = new HashSet<ToolKind>();
      if (Matches(_allowed, "read") && !Matches(_denied, "read"))
      {
        kinds.Add(ToolKind.Read);
      }

      if (_reportOnly || (Matches(_allowed, "write") && !Matches(_denied, "write")))
      {
        kinds.Add(ToolKind.Write);
      }

      if (_allowed.Any(p => p == "shell" || ShellPattern().IsMatch(p)) && !Matches(_denied, "shell"))
      {
        kinds.Add(ToolKind.Shell);
      }

      return kinds;
    }
  }

  public ToolDecision Decide(ToolRequest request) => request.Kind switch
  {
    ToolKind.Url => ToolDecision.Deny("agents have no network access"),
    ToolKind.Mcp => ToolDecision.Deny("MCP tools are not available to factory runs"),
    ToolKind.Other => ToolDecision.Deny($"'{request.Name}' is not a tool factory runs may use"),
    ToolKind.Read => DecidePath(request, "read"),
    ToolKind.Write => DecideWrite(request),
    ToolKind.Shell => DecideShell(request),
    _ => ToolDecision.Deny("unknown request"),
  };

  private ToolDecision DecideWrite(ToolRequest request)
  {
    // A report-only run writes its run report and nothing else, whatever the run type says about write.
    if (_reportOnly)
    {
      return !string.IsNullOrWhiteSpace(request.Path) && IsInsideWorkspace(request.Path) && IsRunReport(request.Path)
        ? ToolDecision.Allow("the run report")
        : ToolDecision.Deny("a report-only run writes only its run report");
    }

    var inside = DecidePath(request, "write");
    if (!inside.Allowed)
    {
      return inside;
    }

    var relative = Relative(request.Path!);
    if (IsRunReport(request.Path!))
    {
      return ToolDecision.Allow("the run report");
    }

    if (relative.StartsWith(FactoryFolder + "/", StringComparison.OrdinalIgnoreCase))
    {
      return ToolDecision.Deny("the bundle is read-only");
    }

    // Git's own files would let the agent run commands when the executor next calls git (core.fsmonitor, hooks).
    if (ProtectedPaths.IsGitMetadata(relative))
    {
      return ToolDecision.Deny($"{relative} is git metadata");
    }

    var hit = ProtectedPaths.Hit(relative, _protectedPaths);
    return hit is null ? inside : ToolDecision.Deny($"{relative} is under the protected path {hit}");
  }

  private ToolDecision DecidePath(ToolRequest request, string pattern)
  {
    if (string.IsNullOrWhiteSpace(request.Path))
    {
      return ToolDecision.Deny($"{pattern} without a path");
    }

    if (!IsInsideWorkspace(request.Path))
    {
      return ToolDecision.Deny($"{request.Path} is outside the workspace");
    }

    if (Matches(_denied, pattern))
    {
      return ToolDecision.Deny($"'{pattern}' is denied for this run type");
    }

    return Matches(_allowed, pattern)
      ? ToolDecision.Allow($"'{pattern}' is allowed")
      : ToolDecision.Deny($"'{pattern}' is not allowed for this run type");
  }

  private ToolDecision DecideShell(ToolRequest request)
  {
    var command = (request.Command ?? "").Trim();
    if (command.Length == 0)
    {
      return ToolDecision.Deny("empty command");
    }

    if (ChainOrSubstitution().IsMatch(command))
    {
      return ToolDecision.Deny("commands that chain, pipe, redirect or substitute other commands are not allowed");
    }

    if (request.Urls is { Count: > 0 } || UrlInText().IsMatch(command))
    {
      return ToolDecision.Deny("agents have no network access");
    }

    var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    var program = System.IO.Path.GetFileNameWithoutExtension(words[0]).ToLowerInvariant();
    if (NetworkCommands.Contains(program))
    {
      return ToolDecision.Deny($"'{program}' reaches the network");
    }

    if (program == "git" && words.Skip(1).Any(w => w is "push" or "fetch" or "pull" or "clone" or "remote" or "submodule" or "ls-remote"))
    {
      return ToolDecision.Deny("git commands that reach a remote are not allowed; the orchestrator pushes");
    }

    var denied = _denied.FirstOrDefault(p => ShellPatternMatches(p, command));
    if (denied is not null)
    {
      return ToolDecision.Deny($"'{denied}' is denied for this run type");
    }

    var allowed = _allowed.FirstOrDefault(p => ShellPatternMatches(p, command));
    return allowed is null
      ? ToolDecision.Deny($"'{command}' matches no allowed shell command")
      : ToolDecision.Allow($"'{allowed}' is allowed");
  }

  // "shell" allows every command; "shell(dotnet test)" allows commands that are, or start with, "dotnet test".
  private static bool ShellPatternMatches(string pattern, string command)
  {
    if (pattern == "shell")
    {
      return true;
    }

    var match = ShellPattern().Match(pattern);
    if (!match.Success)
    {
      return false;
    }

    var prefix = Normalize(match.Groups[1].Value);
    var text = Normalize(command);
    return text == prefix || text.StartsWith(prefix + " ", StringComparison.Ordinal);
  }

  private static string Normalize(string command) => string.Join(' ', command.Split(' ', StringSplitOptions.RemoveEmptyEntries));

  private static bool Matches(IEnumerable<string> patterns, string name) => patterns.Any(p => p == name);

  private bool IsInsideWorkspace(string path)
  {
    var full = System.IO.Path.GetFullPath(path, _workspace);
    return IsUnderWorkspace(full) && LinksStayInside(full);
  }

  private bool IsUnderWorkspace(string full) =>
    full == _workspace || full.StartsWith(_workspace + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal);

  // A symbolic link inside the workspace may point outside it: every existing part of the path is resolved.
  private bool LinksStayInside(string full)
  {
    for (var current = full; current is not null && IsUnderWorkspace(current) && current != _workspace; current = System.IO.Path.GetDirectoryName(current))
    {
      FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
      if (entry.Exists && entry.LinkTarget is not null)
      {
        var target = entry.ResolveLinkTarget(returnFinalTarget: true);
        if (target is null || !IsUnderWorkspace(System.IO.Path.GetFullPath(target.FullName)))
        {
          return false;
        }
      }
    }

    return true;
  }

  private bool IsRunReport(string path) => Relative(path) == RunReportFile.RelativePath;

  private string Relative(string path) =>
    System.IO.Path.GetRelativePath(_workspace, System.IO.Path.GetFullPath(path, _workspace)).Replace('\\', '/');

  [GeneratedRegex(@"&&|\|\||[;|&`<>]|\$\(|\r|\n")]
  private static partial Regex ChainOrSubstitution();

  [GeneratedRegex(@"[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase)]
  private static partial Regex UrlInText();

  [GeneratedRegex(@"^shell\((.+)\)$")]
  private static partial Regex ShellPattern();
}
