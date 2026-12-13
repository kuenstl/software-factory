using Factory.Executors.Copilot;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-002 AC29, ADR-0082: each allowed tool use of a one-shot agent is told in a few words.</summary>
public sealed class ToolActivityTests : IDisposable
{
  private readonly TempDirectory _workspace = new();

  public void Dispose() => _workspace.Dispose();

  private string? Describe(ToolKind kind, string name, string? path = null) =>
    ToolActivity.Describe(new ToolRequest(kind, name, Path: path), _workspace.Path);

  [Fact]
  public void Describe_WhenAFileInsideTheWorkspaceIsRead_ShouldNameItRelativeWithForwardSlashes() =>
    Assert.Equal("Reading src/Acme/Thermostat.cs", Describe(ToolKind.Read, "read", Path.Combine(_workspace.Path, "src", "Acme", "Thermostat.cs")));

  [Fact]
  public void Describe_WhenARelativePathIsRead_ShouldKeepIt() =>
    Assert.Equal("Reading README.md", Describe(ToolKind.Read, "Read", "README.md"));

  [Fact]
  public void Describe_WhenAPathOutsideTheWorkspaceIsRead_ShouldNameOnlyTheFile() =>
    Assert.Equal("Reading hosts", Describe(ToolKind.Read, "read", Path.Combine(Path.GetTempPath(), "elsewhere", "hosts")));

  [Fact]
  public void Relative_WhenThePathIsInsideTheWorkspace_ShouldGiveItRelativeWithForwardSlashes() =>
    Assert.Equal("src/Acme/Thermostat.cs", ToolActivity.Relative(Path.Combine(_workspace.Path, "src", "Acme", "Thermostat.cs"), _workspace.Path));

  [Theory]
  [InlineData("README.md", "README.md")]
  [InlineData(".", ".")]
  [InlineData(null, null)]
  public void Relative_WhenThePathIsRelativeOrMissing_ShouldKeepIt(string? path, string? expected) =>
    Assert.Equal(expected, ToolActivity.Relative(path, _workspace.Path));

  [Fact]
  public void Relative_WhenThePathIsOutsideTheWorkspace_ShouldKeepItWhole()
  {
    var outside = Path.Combine(Path.GetTempPath(), "elsewhere", "hosts");

    Assert.Equal(outside, ToolActivity.Relative(outside, _workspace.Path));
  }

  [Theory]
  [InlineData("Grep", "Searching the code")]
  [InlineData("Glob", "Looking for files")]
  [InlineData("LS", "Looking at the repository")]
  public void Describe_WhenTheAgentSearchesOrLists_ShouldSaySo(string name, string expected) =>
    Assert.Equal(expected, Describe(ToolKind.Read, name, "."));

  [Fact]
  public void Describe_WhenACommandRuns_ShouldNotShowItsText() =>
    Assert.Equal("Running a command", ToolActivity.Describe(new ToolRequest(ToolKind.Shell, "shell", Command: "git log --oneline"), _workspace.Path));

  [Fact]
  public void Describe_WhenTheRequestIsNoReadOrCommand_ShouldSayNothing() =>
    Assert.Null(Describe(ToolKind.Url, "url"));

  [Fact]
  public void Decide_WhenTheRequestIsAllowed_ShouldReportItAndWhenDeniedNot()
  {
    var lines = new List<string>();
    var policy = new ToolPolicy(_workspace.Path, TestBundles.For("ACME-101").Manifest with { AllowedTools = ["read"], DeniedTools = [] });
    var host = new CollectingHost(policy, new Recorder(lines), _workspace.Path);

    host.Decide(new ToolRequest(ToolKind.Read, "read", Path: "src/A.cs"));
    host.Decide(new ToolRequest(ToolKind.Shell, "shell", Command: "rm -rf ."));

    Assert.Equal(["Reading src/A.cs"], lines);
  }

  private sealed class Recorder(List<string> lines) : IProgress<string>
  {
    public void Report(string value) => lines.Add(value);
  }
}
