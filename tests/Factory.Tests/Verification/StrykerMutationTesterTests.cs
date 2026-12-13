using Factory.Core;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>
/// REQ-bgg8 AC1, AC2, AC4: the Stryker mutation tester with a script in Stryker's place, so no test needs Stryker or the
/// network. The script records its arguments and writes the report a test gives it.
/// </summary>
public sealed class StrykerMutationTesterTests : IDisposable
{
  private const string Project = "tests/App.Tests";
  private const string SourcePatch = "diff --git a/src/App/Clock.cs b/src/App/Clock.cs\n--- a/src/App/Clock.cs\n+++ b/src/App/Clock.cs\n@@ -1 +1 @@\n-a\n+b\n";
  private const string TestPatch = "diff --git a/tests/App.Tests/ClockTests.cs b/tests/App.Tests/ClockTests.cs\n--- a/tests/App.Tests/ClockTests.cs\n+++ b/tests/App.Tests/ClockTests.cs\n@@ -1 +1 @@\n-a\n+b\n";

  private readonly TempDirectory _work = new();

  public void Dispose() => _work.Dispose();

  private string Checkout => Path.Combine(_work.Path, "verify");

  private string Arguments => Path.Combine(_work.Path, "arguments.txt");

  private static readonly MutationSettings Settings = new(60);

  /// <summary>A checkout with the test project folder and a script in Stryker's place that exits with <paramref name="exitCode"/>.</summary>
  private MutationOptions Fake(string? report, int exitCode = 0)
  {
    Directory.CreateDirectory(Path.Combine(Checkout, Project));
    var reportFile = Path.Combine(_work.Path, "report.json");
    if (report is not null)
    {
      File.WriteAllText(reportFile, report);
    }

    var script = Path.Combine(_work.Path, "stryker.sh");
    ExecutableScript.Write(script, $$"""
      #!/bin/sh
      pwd > "{{Arguments}}"
      output=""
      previous=""
      for argument in "$@"; do
        echo "$argument" >> "{{Arguments}}"
        if [ "$previous" = "--output" ]; then output="$argument"; fi
        previous="$argument"
      done
      if [ -f "{{reportFile}}" ]; then mkdir -p "$output/reports" && cp "{{reportFile}}" "$output/reports/mutation-report.json"; fi
      echo "Stryker stopped: the reason"
      exit {{exitCode}}
      """);
    return new MutationOptions { Command = script, Project = Project, Timeout = TimeSpan.FromMinutes(1) };
  }

  private static string Report(string file, params string[] statuses) => System.Text.Json.JsonSerializer.Serialize(new
  {
    files = new Dictionary<string, object>
    {
      [file] = new { mutants = statuses.Select((s, i) => new { id = $"{i}", mutatorName = "Arithmetic mutation", status = s, location = new { start = new { line = i + 1 } } }) },
    },
  });

  [Fact]
  public async Task RunAsync_WhenThePatchChangesNoSourceFile_ShouldNotRunStryker()
  {
    var result = await new StrykerMutationTester(new MutationOptions { Command = "does-not-exist" }).RunAsync(Checkout, TestPatch, Settings);

    Assert.False(result.Ran);
    Assert.Equal("not run: no source file changed", result.Summary);
  }

  [Fact]
  public async Task RunAsync_WhenTheTestProjectFolderIsMissing_ShouldNotRun()
  {
    Directory.CreateDirectory(Checkout);

    var result = await new StrykerMutationTester(new MutationOptions { Project = "tests/Missing" }).RunAsync(Checkout, SourcePatch, Settings);

    Assert.Equal("not run: the test project folder tests/Missing does not exist", result.Summary);
  }

  [Fact]
  public async Task RunAsync_WhenStrykerWritesAReport_ShouldMutateTheChangedFilesAndCountTheMutants()
  {
    if (OperatingSystem.IsWindows())
    {
      return; // The script is a shell script.
    }

    var options = Fake(Report(Path.Combine(Checkout, "src", "App", "Clock.cs"), "Killed", "Killed", "Survived", "Ignored"));

    var result = await new StrykerMutationTester(options).RunAsync(Checkout, SourcePatch, Settings);

    Assert.True(result.Ran);
    Assert.Equal((2, 1), (result.Killed, result.Survived));
    Assert.Equal("src/App/Clock.cs:3 Arithmetic mutation survived", result.Summary);
    var arguments = File.ReadAllLines(Arguments);
    Assert.Equal(Path.Combine(Checkout, Project), arguments[0]);
    Assert.Equal(["--mutate", Path.Combine(Checkout, "src/App/Clock.cs"), "--reporter", "json", "--output"], arguments[1..6]);
  }

  [Fact]
  public async Task RunAsync_WhenStrykerFails_ShouldNotRunWithItsLastLine()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var options = Fake(report: null, exitCode: 3);

    var result = await new StrykerMutationTester(options).RunAsync(Checkout, SourcePatch, Settings);

    Assert.False(result.Ran);
    Assert.Equal($"not run: {options.Command} exited with 3: Stryker stopped: the reason", result.Summary);
  }

  [Fact]
  public async Task RunAsync_WhenStrykerWritesNoReport_ShouldNotRun()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var options = Fake(report: null);

    var result = await new StrykerMutationTester(options).RunAsync(Checkout, SourcePatch, Settings);

    Assert.Equal($"not run: {options.Command} wrote no report", result.Summary);
  }

  [Fact]
  public async Task RunAsync_WhenTheReportIsNotJson_ShouldNotRun()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var options = Fake("not json");

    var result = await new StrykerMutationTester(options).RunAsync(Checkout, SourcePatch, Settings);

    Assert.StartsWith("not run: the report could not be read: ", result.Summary, StringComparison.Ordinal);
  }

  [Fact]
  public async Task RunAsync_WhenTheCommandDoesNotExist_ShouldNotRun()
  {
    Directory.CreateDirectory(Path.Combine(Checkout, Project));
    var options = new MutationOptions { Command = Path.Combine(_work.Path, "no-such-stryker"), Project = Project };

    var result = await new StrykerMutationTester(options).RunAsync(Checkout, SourcePatch, Settings);

    Assert.StartsWith($"not run: {options.Command} could not be started", result.Summary, StringComparison.Ordinal);
  }

  [Fact]
  public async Task RunAsync_WhenTheToolManifestCannotBeRestored_ShouldNotRun()
  {
    Directory.CreateDirectory(Path.Combine(Checkout, Project));
    Directory.CreateDirectory(Path.Combine(Checkout, ".config"));
    await File.WriteAllTextAsync(Path.Combine(Checkout, ".config", "dotnet-tools.json"), "not a manifest");

    var result = await new StrykerMutationTester(new MutationOptions { Project = Project, Timeout = TimeSpan.FromMinutes(2) }).RunAsync(Checkout, SourcePatch, Settings);

    Assert.StartsWith("not run: dotnet tool restore failed: ", result.Summary, StringComparison.Ordinal);
  }

  [Fact]
  public async Task RunAsync_WhenStrykerTakesTooLong_ShouldNotRun()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    Directory.CreateDirectory(Path.Combine(Checkout, Project));
    var script = Path.Combine(_work.Path, "slow.sh");
    ExecutableScript.Write(script, "#!/bin/sh\nexec sleep 30\n");

    var result = await new StrykerMutationTester(new MutationOptions { Command = script, Project = Project, Timeout = TimeSpan.FromMilliseconds(200) })
      .RunAsync(Checkout, SourcePatch, Settings);

    Assert.Equal("not run: stopped after 00:00:00.2000000", result.Summary);
  }
}
