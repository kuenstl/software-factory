using System.IO.Compression;
using Factory.Core.Execution;
using Factory.Executors.TeamCity;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>
/// REQ-014 AC2: teamcity/factory-ai-run.sh as a TeamCity agent runs it, with a stand-in for the
/// Copilot CLI that edits a file and writes a run report. Needs bash and git, like the agents.
/// </summary>
public sealed class AgentScriptTests : IAsyncLifetime
{
  private DemoSourceRepository _source = null!;
  private readonly TempDirectory _temp = new();

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _temp.Dispose();
  }

  // Records its arguments, changes the thermostat, writes the run report and the usage file.
  private const string StandInCopilot = """
    #!/usr/bin/env bash
    printf '%s\n' "$@" > ../copilot-args-seen
    sed -i 's/public const double Hysteresis = 0.5;/public const double Hysteresis = 0.4;/' src/Acme.Thermostat/Thermostat.cs
    printf '## Summary\n\nChanged the band.\n\n## Open questions\n\n- None\n\n## Steps taken\n\n- Edited Thermostat.cs\n' > .factory/run-report.md
    echo '{"models":[{"inputTokens":3,"outputTokens":4}]}' > .factory/out/usage.json
    echo '{"type":"assistant","text":"done"}'
    """;

  private async Task<string> RunScriptAsync(string testCommand)
  {
    var checkout = Path.Combine(_temp.Path, "checkout");
    await Git.RunAsync(_temp.Path, "clone", "--quiet", _source.Path, checkout);
    var bundle = TestBundles.For("ACME-101") with { Directory = Path.Combine(_temp.Path, "bundle"), Prompt = "Do it." };
    Directory.CreateDirectory(bundle.Directory);
    File.WriteAllText(Path.Combine(bundle.Directory, "task.md"), "# ACME-101");
    var manifest = bundle.Manifest with { TestCommand = testCommand };
    ZipFile.ExtractToDirectory(new MemoryStream(TeamCityExecutor.Zip(bundle with { Manifest = manifest }, new WorkspaceInfo("", "main", _source.BaseCommit), null)), Path.Combine(checkout, ".factory"));

    var bin = Path.Combine(_temp.Path, "bin");
    Directory.CreateDirectory(bin);
    var copilot = Path.Combine(bin, "copilot");
    File.WriteAllText(copilot, StandInCopilot.Replace("\r\n", "\n"));
    await ProcessRun.RunAsync(bin, "chmod", ["+x", "copilot"], new Dictionary<string, string>());

    var run = await ProcessRun.RunAsync(checkout, "bash", [".factory/agent/run.sh"], new Dictionary<string, string> { ["PATH"] = bin + ":" + Environment.GetEnvironmentVariable("PATH") });
    Assert.Equal(0, run.ExitCode);
    return Path.Combine(checkout, "factory-out");
  }

  [Fact]
  public async Task RunScript_WhenTheAgentChangesAFile_ShouldPublishThePatchReportUsageAndTests()
  {
    var output = await RunScriptAsync("echo Passed!  - Failed:     0, Passed:     9, Skipped:     0, Total:     9");

    Assert.Equal("0", File.ReadAllText(Path.Combine(output, "agent-exit-code")).Trim());
    var patch = File.ReadAllText(Path.Combine(output, "patch.diff"));
    Assert.Contains("+    public const double Hysteresis = 0.4;", patch);
    Assert.DoesNotContain(".factory", patch);
    Assert.Contains("Changed the band.", File.ReadAllText(Path.Combine(output, "run-report.md")));
    Assert.Contains("inputTokens", File.ReadAllText(Path.Combine(output, "usage.json")));
    Assert.Contains("Passed: 9", File.ReadAllText(Path.Combine(output, "test-output.txt")));
    Assert.Equal("0", File.ReadAllText(Path.Combine(output, "test-exit-code")).Trim());
  }

  [Fact]
  public async Task RunScript_WhenStartingTheCli_ShouldPassThePromptAndTheRunTypesRules()
  {
    var output = await RunScriptAsync("true");

    var seen = File.ReadAllLines(Path.Combine(output, "..", "..", "copilot-args-seen"));
    Assert.Equal("-p", seen[0]);
    Assert.Contains(".factory/run-report.md", string.Join('\n', seen));
    Assert.Contains("--allow-tool=shell(dotnet test)", seen);
    Assert.Contains("--deny-tool=shell(git push)", seen);
    Assert.Contains("--no-ask-user", seen);
  }
}
