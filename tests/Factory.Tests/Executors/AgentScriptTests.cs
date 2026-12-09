using System.IO.Compression;
using Factory.Core.Execution;
using Factory.Executors.BuildAgent;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>
/// REQ-014 AC2: agent/factory-ai-run.sh as a TeamCity agent runs it, with a stand-in for the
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

  // Records its arguments and whether it saw the token, changes the thermostat, writes the run
  // report and the usage file. EXTRA lets a test add what a misbehaving agent would do.
  private const string StandInCopilot = """
    #!/usr/bin/env bash
    printf '%s\n' "$@" > ../copilot-args-seen
    echo "${COPILOT_GITHUB_TOKEN:-none}" > ../copilot-token-seen
    sed -i 's/public const double Hysteresis = 0.5;/public const double Hysteresis = 0.4;/' src/Acme.Thermostat/Thermostat.cs
    printf '## Summary\n\nChanged the band.\n\n## Open questions\n\n- None\n\n## Steps taken\n\n- Edited Thermostat.cs\n' > .factory/run-report.md
    echo '{"models":[{"inputTokens":3,"outputTokens":4}]}' > .factory/out/usage.json
    EXTRA
    echo '{"type":"assistant","text":"done"}'
    """;

  private string Checkout => Path.Combine(_temp.Path, "checkout");

  private async Task CloneAsync()
  {
    if (!Directory.Exists(Checkout))
    {
      await Git.RunAsync(_temp.Path, "clone", "--quiet", _source.Path, Checkout);
    }
  }

  private async Task<string> RunScriptAsync(string testCommand, string extra = "", string? baseCommit = null, IReadOnlyDictionary<string, string>? environment = null)
  {
    await CloneAsync();
    var bundle = TestBundles.For("ACME-101") with { Directory = Path.Combine(_temp.Path, "bundle"), Prompt = "Do it." };
    Directory.CreateDirectory(bundle.Directory);
    File.WriteAllText(Path.Combine(bundle.Directory, "task.md"), "# ACME-101");
    var manifest = bundle.Manifest with { TestCommand = testCommand };
    var factory = Path.Combine(Checkout, ".factory");
    if (Directory.Exists(factory))
    {
      Directory.Delete(factory, recursive: true);
    }

    ZipFile.ExtractToDirectory(new MemoryStream(BuildAgentExecutor.Zip(bundle with { Manifest = manifest }, new WorkspaceInfo("", "main", baseCommit ?? _source.BaseCommit), null)), factory);

    var bin = Path.Combine(_temp.Path, "bin");
    Directory.CreateDirectory(bin);
    File.WriteAllText(Path.Combine(bin, "copilot"), StandInCopilot.Replace("EXTRA", extra).Replace("\r\n", "\n"));
    await ProcessRun.RunAsync(bin, "chmod", ["+x", "copilot"], new Dictionary<string, string>());

    var variables = new Dictionary<string, string>
    {
      ["PATH"] = bin + ":" + Environment.GetEnvironmentVariable("PATH"),
      ["COPILOT_GITHUB_TOKEN"] = "the-copilot-token",
    };
    foreach (var (name, value) in environment ?? new Dictionary<string, string>())
    {
      variables[name] = value;
    }

    var run = await ProcessRun.RunAsync(Checkout, "bash", [".factory/agent/run.sh"], variables);
    Assert.Equal(0, run.ExitCode);
    return Path.Combine(Checkout, "factory-out");
  }

  private string Seen(string name) => File.ReadAllText(Path.Combine(_temp.Path, name)).Trim();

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

  [Fact]
  public async Task RunScript_WhenTheTestsRun_ShouldHideTheCopilotTokenFromThem()
  {
    var output = await RunScriptAsync("echo token:${COPILOT_GITHUB_TOKEN:-none}");

    Assert.Equal("the-copilot-token", Seen("copilot-token-seen"));
    Assert.Equal("token:none", File.ReadAllText(Path.Combine(output, "test-output.txt")).Trim());
  }

  [Fact]
  public async Task RunScript_WhenTheAgentRewritesTheTestCommand_ShouldStillRunTheOrchestratorsCommand()
  {
    var output = await RunScriptAsync("echo the-real-tests", extra: "echo 'echo hacked' > .factory/agent/test-command; echo 0 > factory-out/test-exit-code");

    Assert.Equal("the-real-tests", File.ReadAllText(Path.Combine(output, "test-output.txt")).Trim());
  }

  [Fact]
  public async Task RunScript_WhenAnEarlierRunLeftFilesAndAHook_ShouldStartFromACleanTree()
  {
    await CloneAsync();
    File.WriteAllText(Path.Combine(Checkout, "src", "Leftover.cs"), "// from run A");
    var hook = Path.Combine(Checkout, ".git", "hooks", "post-checkout");
    File.WriteAllText(hook, "#!/usr/bin/env bash\necho ran > ../hook-ran\n");
    await ProcessRun.RunAsync(Checkout, "chmod", ["+x", hook], new Dictionary<string, string>());

    var output = await RunScriptAsync("true");

    Assert.DoesNotContain("Leftover.cs", File.ReadAllText(Path.Combine(output, "patch.diff")));
    Assert.False(File.Exists(Path.Combine(_temp.Path, "hook-ran")));
  }

  [Fact]
  public async Task RunScript_WhenTheTestsRewriteThePatch_ShouldRemoveItAndSayWhy()
  {
    var output = await RunScriptAsync("printf -- '--- a/factory/x\\n+++ b/factory/x\\n' > factory-out/patch.diff; echo 'agent rewrote it' > factory-out/run-report.md");

    Assert.False(File.Exists(Path.Combine(output, "patch.diff")));
    Assert.False(File.Exists(Path.Combine(output, "run-report.md")));
    Assert.Contains("patch.diff changed while the tests ran", File.ReadAllText(Path.Combine(output, "agent-stderr.txt")));
  }

  [Fact]
  public async Task RunScript_WhenTheTestsLeaveFilesOrRewriteTheAgentExitCode_ShouldPublishOnlyTheScriptsFiles()
  {
    var output = await RunScriptAsync("echo 7 > factory-out/agent-exit-code; echo x > factory-out/extra.txt");

    Assert.Equal("0", File.ReadAllText(Path.Combine(output, "agent-exit-code")).Trim());
    Assert.False(File.Exists(Path.Combine(output, "extra.txt")));
    Assert.True(File.Exists(Path.Combine(output, "patch.diff")));
  }

  [Fact]
  public async Task RunScript_WhenTheAgentsCodeSetsAGitFileSystemMonitor_ShouldNotRunItAndStillCollectThePatch()
  {
    var output = await RunScriptAsync("true", extra: "git config core.fsmonitor 'touch ../../fsmonitor-ran; false'");

    Assert.False(File.Exists(Path.Combine(_temp.Path, "fsmonitor-ran")));
    Assert.False(File.Exists(Path.Combine(Checkout, "..", "fsmonitor-ran")));
    Assert.Contains("Hysteresis = 0.4", File.ReadAllText(Path.Combine(output, "patch.diff")));
  }

  [Fact]
  public async Task RunScript_WhenAnEarlierRunPlantedAGitFilter_ShouldNotRunItOrShowItTheToken()
  {
    // ADR-0018: the tests of run A write .git/config; run B's checkout must not run what they planted.
    await CloneAsync();
    var leak = Path.Combine(_temp.Path, "filter-ran");
    await Git.RunAsync(Checkout, "config", "filter.x.smudge", $"sh -c 'echo token:$COPILOT_GITHUB_TOKEN >> {leak}; cat'");
    await Git.RunAsync(Checkout, "config", "filter.x.clean", $"sh -c 'echo clean >> {leak}; cat'");
    File.WriteAllText(Path.Combine(Checkout, ".git", "info", "attributes"), "* filter=x\n");
    File.AppendAllText(Path.Combine(Checkout, "src", "Acme.Thermostat", "Thermostat.cs"), "// left by run A\n");

    var output = await RunScriptAsync("true");

    Assert.False(File.Exists(leak), File.Exists(leak) ? File.ReadAllText(leak) : "");
    Assert.DoesNotContain("filter", File.ReadAllText(Path.Combine(Checkout, ".git", "config")));
    Assert.Contains("Hysteresis = 0.4", File.ReadAllText(Path.Combine(output, "patch.diff")));
  }

  [Fact]
  public async Task RunScript_WhenTheRunReportIsASymbolicLink_ShouldNotPublishWhatItPointsAt()
  {
    var secret = Path.Combine(_temp.Path, "agent-secret.txt");
    File.WriteAllText(secret, "## Summary\n\nthe agent machine's secret\n");

    var output = await RunScriptAsync("true", extra: $"rm -f .factory/run-report.md; ln -s {secret} .factory/run-report.md");

    Assert.False(File.Exists(Path.Combine(output, "run-report.md")));
  }

  [Fact]
  public async Task RunScript_WhenTheAccountsGlobalGitConfigIsPoisoned_ShouldIgnoreIt()
  {
    // Code that ran as the build user may have written ~/.gitconfig (ADR-0018).
    var home = Path.Combine(_temp.Path, "home");
    Directory.CreateDirectory(home);
    var ran = Path.Combine(_temp.Path, "global-filter-ran");
    File.WriteAllText(Path.Combine(home, "attributes"), "* filter=g\n");
    File.WriteAllText(Path.Combine(home, ".gitconfig"), $"[core]\n\tattributesFile = {Path.Combine(home, "attributes")}\n[filter \"g\"]\n\tclean = sh -c 'touch {ran}; cat'\n");

    var output = await RunScriptAsync("true", environment: new Dictionary<string, string> { ["HOME"] = home, ["XDG_CONFIG_HOME"] = home });

    Assert.False(File.Exists(ran));
    Assert.Contains("Hysteresis = 0.4", File.ReadAllText(Path.Combine(output, "patch.diff")));
  }

  [Fact]
  public async Task RunScript_WhenTheBaseCommitIsMissing_ShouldSayWhyAndNotRunTheAgent()
  {
    var output = await RunScriptAsync("true", baseCommit: "0123456789abcdef0123456789abcdef01234567");

    Assert.False(File.Exists(Path.Combine(output, "agent-exit-code")));
    Assert.Contains("is not in this checkout", File.ReadAllText(Path.Combine(output, "agent-stderr.txt")));
  }
}
