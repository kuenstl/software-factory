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
    ["curl", "wget", "ssh", "scp", "sftp", "nc", "ncat", "netcat", "telnet", "ftp", "tftp", "rsync", "socat", "aria2c", "invoke-webrequest", "invoke-restmethod", "iwr", "irm", "gh", "bitsadmin", "certutil", "start-bitstransfer"];

  /// <summary>
  /// Shells and launchers that run a further command, which the policy cannot see into; always denied (ADR-34y8).
  /// A team runs a script by its path (<c>./build.sh</c>) instead.
  /// </summary>
  internal static readonly string[] Launchers =
  [
    "sh", "bash", "zsh", "dash", "ksh", "csh", "tcsh", "fish", "ash", "busybox", "cmd", "command", "powershell", "powershell_ise", "pwsh", "wsl", "wslhost",
    "env", "xargs", "eval", "exec", "source", ".", "nohup", "timeout", "nice", "ionice", "time", "watch", "setsid", "stdbuf", "chroot", "unshare", "nsenter", "script", "expect",
    "sudo", "su", "doas", "runas", "start", "start-process", "saps", "invoke-expression", "iex", "invoke-command", "icm", "invoke-item", "ii", "new-object", "add-type",
    "mshta", "cscript", "wscript", "rundll32", "regsvr32", "forfiles", "schtasks", "at", "conhost", "explorer",
  ];

  /// <summary>
  /// Programs that run code given to them; denied unless an allowed <c>shell(&lt;command&gt;)</c> names them, and never
  /// with inline code (<c>-c</c>, <c>-e</c>, <c>--eval</c>, <c>-exec</c>, ADR-34y8).
  /// </summary>
  internal static readonly string[] Interpreters =
    ["python", "pythonw", "py", "node", "nodejs", "deno", "bun", "perl", "ruby", "irb", "php", "lua", "luajit", "rscript", "tclsh", "wish", "osascript", "awk", "gawk", "mawk", "nawk", "sed", "find", "jshell", "groovy", "scala", "dotnet-script", "csi"];

  /// <summary>git subcommands that reach a remote or change git's configuration, which git would act on later in the orchestrator's mirror.</summary>
  private static readonly string[] DeniedGitCommands =
    ["push", "fetch", "pull", "clone", "remote", "submodule", "ls-remote", "config", "maintenance", "credential", "credential-store", "credential-cache", "send-email", "request-pull", "daemon", "svn", "p4", "archimport", "cvsimport", "http-fetch", "http-push", "upload-pack", "receive-pack", "fsmonitor--daemon",
     "send-pack", "fetch-pack", "imap-send", "instaweb", "web--browse",
     // These run a program their arguments or git's configuration name (bisect run, --tree-filter, a diff or merge tool).
     "bisect", "difftool", "mergetool", "filter-branch"];

  /// <summary>git's global options that change its configuration, the program it runs or the repository it works in.</summary>
  private static readonly string[] DeniedGitOptions = ["-c", "-C", "--git-dir", "--work-tree", "--exec-path", "--config-env", "--namespace", "--super-prefix", "--attr-source"];

  /// <summary>Options of git subcommands that name a remote or a program git then starts.</summary>
  private static readonly string[] ProgramOptions = ["--remote", "--upload-pack", "--receive-pack", "--exec", "--extcmd", "--open-files-in-pager"];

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
    // GIT~1 is .git and FACTOR~1 is .factory where Windows keeps 8.3 names; the rules below compare names as written.
    if (OperatingSystem.IsWindows() && HasShortName(relative))
    {
      return ToolDecision.Deny($"{relative} has a Windows short name (~1); write the file by its full name");
    }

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

    var hard = HardRule(command);
    if (hard is not null)
    {
      return ToolDecision.Deny(hard);
    }

    var denied = _denied.FirstOrDefault(p => ShellPatternMatches(p, command, anyFolder: true));
    if (denied is not null)
    {
      return ToolDecision.Deny($"'{denied}' is denied for this run type");
    }

    var allowed = _allowed.FirstOrDefault(p => ShellPatternMatches(p, command, anyFolder: false));
    return allowed is null
      ? ToolDecision.Deny($"'{command}' matches no allowed shell command")
      : ToolDecision.Allow($"'{allowed}' is allowed");
  }

  /// <summary>The rules that hold whatever the run type allows, on the command's words without quotes or carets (ADR-34y8).</summary>
  private string? HardRule(string command)
  {
    var words = Words(command).Select(Unquote).Where(w => w.Length > 0).ToArray();
    if (words.Length == 0)
    {
      return "empty command";
    }

    if (!PlainProgram().IsMatch(words[0]))
    {
      return $"'{words[0]}' is not a plain program name or path";
    }

    var program = ProgramName(words[0], anyFolder: true);
    var family = Family(program);
    if (NetworkCommands.Contains(program) || NetworkCommands.Contains(family))
    {
      return $"'{program}' reaches the network";
    }

    if (Launchers.Contains(program) || Launchers.Contains(family))
    {
      return $"'{program}' runs a further command the policy cannot see; run a script by its path instead";
    }

    if (Interpreters.Contains(family))
    {
      if (words.Skip(1).Any(InlineCode))
      {
        return $"'{program}' with inline code is not allowed";
      }

      if (!_allowed.Any(p => NamesProgram(p, family)))
      {
        return $"'{program}' runs code and no allowed shell command names it";
      }
    }

    // git-push, git-remote-https and the like are git's subcommands started directly from its libexec folder.
    if (program.StartsWith("git-", StringComparison.Ordinal) && (DeniedGitCommands.Contains(program[4..]) || program.StartsWith("git-remote-", StringComparison.Ordinal)))
    {
      return "git commands that reach a remote or change git's configuration are not allowed; the orchestrator pushes";
    }

    return family == "git" ? GitRule(words) : null;
  }

  private static string? GitRule(string[] words)
  {
    var i = 1;
    for (; i < words.Length && words[i].StartsWith('-'); i++)
    {
      var option = words[i].Split('=')[0];
      if (DeniedGitOptions.Contains(option, StringComparer.Ordinal) || (option.StartsWith("-c", StringComparison.Ordinal) && !option.StartsWith("--", StringComparison.Ordinal)))
      {
        return $"git's global option '{option}' is not allowed";
      }
    }

    var subcommand = i < words.Length ? words[i].ToLowerInvariant() : "";
    // remote-ext, remote-fd and the like are git's remote helpers; remote-ext starts the program it is given.
    if (DeniedGitCommands.Contains(subcommand) || subcommand.StartsWith("remote-", StringComparison.Ordinal))
    {
      return "git commands that reach a remote or change git's configuration are not allowed; the orchestrator pushes";
    }

    return words.Skip(i).Any(w => LongProgramOption(w) || ShortProgramOption(subcommand, w))
      ? "git options that reach a remote or run a program are not allowed"
      : null;
  }

  // git takes a long option by any prefix that names only one (--ex is --exec for rebase), so a word that a
  // program option starts with is denied like one that starts with it (--exec=cmd, --remote-url).
  private static bool LongProgramOption(string word)
  {
    var name = word.Split('=')[0];
    return name.Length > 2 && name.StartsWith("--", StringComparison.Ordinal)
      && ProgramOptions.Any(o => name.StartsWith(o, StringComparison.OrdinalIgnoreCase) || o.StartsWith(name, StringComparison.OrdinalIgnoreCase));
  }

  // rebase -x <command> and grep -O<pager> are the short forms of --exec and --open-files-in-pager, also inside a
  // cluster (-ix, -nO<pager>); -x and -O mean something harmless elsewhere (git clean -x, git diff -O<order file>).
  private static bool ShortProgramOption(string subcommand, string word) =>
    word.Length > 1 && word[0] == '-' && word[1] != '-'
    && ((subcommand == "rebase" && word.Contains('x', StringComparison.Ordinal))
      || (subcommand == "grep" && word.Contains('O', StringComparison.Ordinal)));

  // -c, -e, --eval, -exec, and short clusters such as -ne or -Bc: code in the arguments rather than in a file.
  private static bool InlineCode(string word)
  {
    var w = word.ToLowerInvariant();
    return w is "-c" or "-e" or "-p" or "-r" or "--eval" or "--print" or "--command" or "eval" or "-exec" or "-execdir" or "-ok" or "-okdir" or "-fprint"
      || (ShortOptionCluster().IsMatch(w) && (w.Contains('c') || w.Contains('e')))
      || w.StartsWith("--eval=", StringComparison.Ordinal) || w.StartsWith("--print=", StringComparison.Ordinal);
  }

  private static bool NamesProgram(string pattern, string family)
  {
    var match = ShellPattern().Match(pattern);
    var words = match.Success ? Words(match.Groups[1].Value) : [];
    return words.Length > 0 && Family(ProgramName(Unquote(words[0]), anyFolder: true)) == family;
  }

  // "shell" allows every command; "shell(dotnet test)" allows commands that are, or start with, "dotnet test".
  // The program is compared without case and Windows extension; anyFolder also ignores its folder (for denied patterns).
  private static bool ShellPatternMatches(string pattern, string command, bool anyFolder)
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

    var prefix = Normalize(match.Groups[1].Value, anyFolder);
    var text = Normalize(command, anyFolder);
    return prefix.Length > 0 && (text == prefix || text.StartsWith(prefix + " ", StringComparison.Ordinal));
  }

  private static string Normalize(string command, bool anyFolder)
  {
    var words = Words(command);
    if (words.Length == 0)
    {
      return "";
    }

    words[0] = ProgramName(Unquote(words[0]), anyFolder);
    return string.Join(' ', words);
  }

  private static string[] Words(string command) => command.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

  // Quotes and cmd's caret escape do not change the program a shell starts: "cu""rl", c^url and 'curl' are curl.
  private static string Unquote(string word) => word.Replace("\"", "").Replace("'", "").Replace("^", "");

  /// <summary>
  /// The program as the policy compares it: lower case, without a Windows extension (<c>.exe</c>, <c>.cmd</c>, <c>.bat</c>,
  /// <c>.com</c>) and, with <paramref name="anyFolder"/>, without its folder (both <c>/</c> and <c>\</c>, on every system).
  /// </summary>
  internal static string ProgramName(string word, bool anyFolder)
  {
    var name = anyFolder ? word[(word.LastIndexOfAny(['/', '\\']) + 1)..] : word;
    name = name.ToLowerInvariant();
    foreach (var extension in (string[])[".exe", ".cmd", ".bat", ".com"])
    {
      if (name.EndsWith(extension, StringComparison.Ordinal) && name.Length > extension.Length)
      {
        return name[..^extension.Length];
      }
    }

    return name;
  }

  // python3.12, pwsh7 and perl5.36 are python, pwsh and perl.
  private static string Family(string program)
  {
    var trimmed = program.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.');
    return trimmed.Length > 0 ? trimmed : program;
  }

  private static bool Matches(IEnumerable<string> patterns, string name) => patterns.Any(p => p == name);

  private bool IsInsideWorkspace(string path)
  {
    var full = System.IO.Path.GetFullPath(path, _workspace);
    return IsUnderWorkspace(full) && LinksStayInside(full);
  }

  private bool IsUnderWorkspace(string full) => IsUnder(full, _workspace, OperatingSystem.IsWindows());

  // The workspace itself: inside it, and it is inside the path.
  private bool IsWorkspace(string full) => IsUnder(_workspace, full, OperatingSystem.IsWindows());

  /// <summary>
  /// Whether <paramref name="full"/> is <paramref name="root"/> or inside it. Windows paths are compared without case,
  /// and there both separators count (<c>C:\Repo</c> is <c>c:/repo</c>); elsewhere paths are case-sensitive.
  /// </summary>
  internal static bool IsUnder(string full, string root, bool windows)
  {
    var comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    if (windows)
    {
      full = full.Replace('/', '\\');
      root = root.Replace('/', '\\');
    }

    var separator = windows ? '\\' : '/';
    root = root.TrimEnd(separator);
    return string.Equals(full, root, comparison) || full.StartsWith(root + separator, comparison);
  }

  // A symbolic link inside the workspace may point outside it: every existing part of the path is resolved.
  private bool LinksStayInside(string full)
  {
    for (var current = full; current is not null && IsUnderWorkspace(current) && !IsWorkspace(current); current = System.IO.Path.GetDirectoryName(current))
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

  /// <summary>Whether a part of <paramref name="relative"/> looks like a Windows 8.3 short name, such as <c>GIT~1</c> for <c>.git</c>.</summary>
  internal static bool HasShortName(string relative) => relative.Split('/', '\\').Any(part => ShortName().IsMatch(part));

  private bool IsRunReport(string path) => Relative(path) == RunReportFile.RelativePath;

  private string Relative(string path) =>
    System.IO.Path.GetRelativePath(_workspace, System.IO.Path.GetFullPath(path, _workspace)).Replace('\\', '/');

  [GeneratedRegex(@"&&|\|\||[;|&`<>]|\$\(|\r|\n")]
  private static partial Regex ChainOrSubstitution();

  [GeneratedRegex(@"[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase)]
  private static partial Regex UrlInText();

  [GeneratedRegex(@"^shell\((.+)\)$")]
  private static partial Regex ShellPattern();

  // A name or a path: no variable ($SHELL, %COMSPEC%, !X!), assignment (A=b), group or script block.
  [GeneratedRegex(@"^[A-Za-z0-9_.~/\\:+@-]+$")]
  private static partial Regex PlainProgram();

  [GeneratedRegex(@"~\d")]
  private static partial Regex ShortName();

  [GeneratedRegex(@"^-[a-z]{2,}$")]
  private static partial Regex ShortOptionCluster();
}
