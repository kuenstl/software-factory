using Factory.Executors.Copilot;
using Factory.Tests.Support;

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
}
