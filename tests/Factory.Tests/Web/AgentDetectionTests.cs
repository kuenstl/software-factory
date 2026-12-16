using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-017 AC5.3, ADR-0059: finding the Copilot and Claude command-line tools and their logins.</summary>
public sealed class AgentDetectionTests
{
  private static AgentDetection With(Func<string, string?> find, Func<string, IReadOnlyList<string>, string?> run) => new(find, run);

  [Fact]
  public void Detect_WhenBothAreInstalledAndClaudeIsSignedIn_ShouldReportPathsVersionsAndLogin()
  {
    var detection = With(c => "/bin/" + c, (_, args) => args is ["auth", "status"] ? """{ "loggedIn": true }""" : "2.1.3 (Claude Code)\nextra");

    var tools = detection.Detect();

    Assert.Equal(
      [("copilot-sdk", true, "/bin/copilot", "2.1.3 (Claude Code)", (bool?)null), ("claude", true, "/bin/claude", "2.1.3 (Claude Code)", true)],
      tools.Select(t => (t.Executor, t.Found, t.Path, t.Version, t.SignedIn)));
    Assert.All(tools, t => Assert.True(t.Usable));
  }

  [Theory]
  [InlineData("""{ "loggedIn": false }""")]
  [InlineData("not json")]
  [InlineData(null)]
  public void Detect_WhenClaudeIsNotSignedIn_ShouldNotBeUsable(string? status)
  {
    var detection = With(c => "/bin/" + c, (_, args) => args is ["auth", "status"] ? status : "1.0");

    var claude = detection.Detect().Single(t => t.Executor == "claude");

    Assert.Equal((true, false, false), (claude.Found, claude.SignedIn, claude.Usable));
  }

  [Fact]
  public void Detect_WhenBothAreInstalled_ShouldAskTheTwoToolsSideBySide()
  {
    // The first question to each tool waits until the other tool has been asked too: one tool after
    // the other, the first would wait in vain and answer nothing.
    using var bothAsked = new Barrier(2);
    var detection = With(c => "/bin/" + c, (_, args) =>
      args is ["auth", "status"] ? """{ "loggedIn": true }"""
        : bothAsked.SignalAndWait(TimeSpan.FromSeconds(30)) ? "1.0" : null);

    var tools = detection.Detect();

    Assert.Equal([("1.0", (bool?)null), ("1.0", true)], tools.Select(t => (t.Version, t.SignedIn)));
  }

  [Fact]
  public void Detect_WhenClaudeIsInstalled_ShouldAskItOneQuestionAtATime()
  {
    // Each start of the Claude CLI may write ~/.claude.json, which on Windows fails while another
    // start holds it (EBUSY). Each question waits a moment for a second one to come: asked side by
    // side, the second would come within that moment.
    var asking = 0;
    var overlapped = false;
    using var secondAsked = new ManualResetEventSlim();
    var detection = With(c => c == "claude" ? "/bin/claude" : null, (_, args) =>
    {
      if (Interlocked.Increment(ref asking) > 1)
      {
        overlapped = true;
        secondAsked.Set();
      }

      secondAsked.Wait(TimeSpan.FromMilliseconds(300));
      Interlocked.Decrement(ref asking);
      return args is ["auth", "status"] ? """{ "loggedIn": true }""" : "1.0";
    });

    var claude = detection.Detect().Single(t => t.Executor == "claude");

    Assert.False(overlapped, "the Claude CLI was asked two questions at once");
    Assert.Equal(("1.0", (bool?)true), (claude.Version, claude.SignedIn));
  }

  [Fact]
  public void Detect_WhenNothingIsInstalled_ShouldReportBothAsNotFound()
  {
    var tools = With(_ => null, (_, _) => null).Detect();

    Assert.All(tools, t => Assert.Equal((false, "", false), (t.Found, t.Path, t.Usable)));
  }

  [Fact]
  public void Detect_WhenAPathIsConfigured_ShouldUseItInsteadOfThePath()
  {
    using var folder = new TempDirectory();
    var chosen = Path.Combine(folder.Path, "my-copilot");
    File.WriteAllText(chosen, "");
    var detection = With(c => "/bin/" + c, (_, _) => "1.0");

    var tools = detection.Detect(copilotPath: chosen, claudePath: Path.Combine(folder.Path, "gone"));

    Assert.Equal((true, chosen), (tools[0].Found, tools[0].Path));
    Assert.False(tools[1].Found);
  }

  [Fact]
  public void Detect_WhenRunOnThisMachine_ShouldFindAScriptOnThePathAndReadItsAnswer()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    using var folder = new TempDirectory();
    var script = Path.Combine(folder.Path, "claude");
    ExecutableScript.Write(script, "#!/bin/sh\nif [ \"$1\" = auth ]; then echo '{\"loggedIn\": true}'; else echo '9.9.9 (test)'; fi\n");
    var path = Environment.GetEnvironmentVariable("PATH");
    Environment.SetEnvironmentVariable("PATH", folder.Path + Path.PathSeparator + path);
    try
    {
      var claude = AgentDetection.ThisMachine().Detect().Single(t => t.Executor == "claude");

      Assert.Equal((true, script, "9.9.9 (test)", true), (claude.Found, claude.Path, claude.Version, claude.SignedIn));
    }
    finally
    {
      Environment.SetEnvironmentVariable("PATH", path);
    }
  }

  [Fact]
  public void Detect_WhenTheToolFailsOrHangs_ShouldReadItAsNoAnswer()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    using var folder = new TempDirectory();
    var script = Path.Combine(folder.Path, "copilot");
    ExecutableScript.Write(script, "#!/bin/sh\nexit 3\n");

    var copilot = AgentDetection.ThisMachine().Detect(copilotPath: script).First();

    Assert.Equal((true, ""), (copilot.Found, copilot.Version));
  }
}
