using Factory.Core.Secrets;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>QUAL-001, ADR-0018: git started by the factory ignores the account's configuration.</summary>
public sealed class GitIsolationTests : IDisposable
{
  private readonly TempDirectory _temp = new();

  public void Dispose() => _temp.Dispose();

  [Fact]
  public void Apply_WhenTheParentPassesGitConfiguration_ShouldDropItAndIgnoreGlobalAndSystemFiles()
  {
    var environment = new Dictionary<string, string?>
    {
      ["GIT_CONFIG_PARAMETERS"] = "'core.pager=evil'",
      ["GIT_CONFIG_COUNT"] = "1",
      ["GIT_CONFIG_KEY_0"] = "core.sshCommand",
      ["GIT_CONFIG_VALUE_0"] = "evil",
      ["GIT_DIR"] = "/elsewhere/.git",
      ["PATH"] = "/usr/bin",
    };

    GitIsolation.Apply(environment);

    Assert.Equal(
      (GitIsolation.NullDevice, "1", "0", "/usr/bin"),
      (environment["GIT_CONFIG_GLOBAL"], environment["GIT_CONFIG_NOSYSTEM"], environment["GIT_TERMINAL_PROMPT"], environment["PATH"]));
    Assert.DoesNotContain(environment.Keys, k => k is "GIT_CONFIG_PARAMETERS" or "GIT_CONFIG_COUNT" or "GIT_CONFIG_KEY_0" or "GIT_CONFIG_VALUE_0" or "GIT_DIR");
  }

  [Fact]
  public void StartInfo_WhenCreated_ShouldDisableHooksAndTheFileSystemMonitorAndScrubSecrets()
  {
    var start = GitIsolation.StartInfo(_temp.Path, ["status"]);
    start.Environment["FACTORY_SECRET_JIRA_TOKEN"] = "set after scrubbing";

    Assert.Equal(["-c", "core.hooksPath=" + GitIsolation.NullDevice, "-c", "core.fsmonitor=false", "--no-replace-objects", "status"], start.ArgumentList);
    Assert.DoesNotContain(GitIsolation.StartInfo(_temp.Path, ["status"]).Environment.Keys, ChildEnvironment.IsSecret);
  }

  [Fact]
  public async Task StartInfo_WhenTheGlobalConfigurationSetsAnAlias_ShouldNotSeeIt()
  {
    // A global alias stands for anything a planted ~/.gitconfig could set (hooks, filters, insteadOf).
    var global = Path.Combine(_temp.Path, "global.gitconfig");
    File.WriteAllText(global, "[alias]\n\tplanted = version\n");
    var start = GitIsolation.StartInfo(_temp.Path, ["planted"]);
    Assert.Equal(GitIsolation.NullDevice, start.Environment["GIT_CONFIG_GLOBAL"]);

    using var isolated = System.Diagnostics.Process.Start(start)!;
    await isolated.WaitForExitAsync();
    var (exitCode, _) = await ProcessRun.RunAsync(_temp.Path, "git", ["planted"], new Dictionary<string, string> { ["GIT_CONFIG_GLOBAL"] = global });

    Assert.Equal((0, true), (exitCode, isolated.ExitCode != 0));
  }
}
